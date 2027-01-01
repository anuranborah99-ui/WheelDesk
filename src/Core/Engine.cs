using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace WheelDesk;

/// <summary>
/// The mapping loop: ~250 times a second it reads the wheel/pedal state and turns it into
/// pointer movement, clicks, scrolling and key presses.
/// </summary>
public sealed class Engine : IDisposable
{
    private readonly HidInput _hid;
    private readonly SynchronizationContext _ui;
    private Thread? _thread;
    private volatile bool _running;
    private volatile Settings _settings;

    public volatile bool UserPaused;
    public volatile bool LearningPaused;
    public volatile bool OskVisible;
    public bool AutoPaused { get; private set; }
    public const string AdminReason = "an admin app";
    public string AutoPauseReason { get; private set; } = "";
    /// <summary>No MOZA R3 (or other allowed controller) connected: WheelDesk stays idle.</summary>
    public volatile bool NoDevice = true;
    public bool Paused => UserPaused || AutoPaused || LearningPaused || NoDevice;
    /// <summary>Raised on the UI thread when the R3 connects (true) or disconnects (false).</summary>
    public event Action<bool>? DeviceConnected;

    // live values for the testpad
    public double LiveGas, LiveBrake;
    public event Action<System.Drawing.Point>? FlashPointer;
    public double LiveSteer, LiveDown, LiveUp, LiveScroll, WheelPixels, PedalPixels;

    public event Action? ToggleKeyboard;
    public event Action? OpenTestpad;
    public event Action? HideKeyboard;
    public Navigator? Nav;
    /// <summary>Raised on the UI thread after a left click from the wheel (used to re-check text focus).</summary>
    public event Action? Clicked;
    /// <summary>Raised on the UI thread after the console-mode paddles switched to another app.</summary>
    public event Action<string>? AppSwitched;
    private bool _menuOn;
    public event Action<int, int>? OskNavigate;
    public event Action? OskPress;
    public event Action? PauseStateChanged;
    /// <summary>The pause button on the wheel was held (UI shows a notice).</summary>
    public event Action? UserPauseToggled;

    // per-action runtime state
    private readonly Dictionary<string, bool> _down = new();
    private readonly Dictionary<string, long> _nextRepeat = new();
    private readonly Dictionary<string, List<ushort>> _heldKeys = new();
    private double _prevWheel = double.NaN;
    private double _remX, _remY, _scrollAcc;
    private bool _altTabActive;
    private long _altTabLast;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private long _lastActiveMs;
    private long _lastAutoCheck;
    private bool _wasPaused;
    private long _dpadSince = -1;
    private bool _bothLatched;
    private bool _altTabNav;
    private readonly HashSet<string> _consumed = new();
    private readonly Dictionary<string, (string action, InputRef input)> _owner = new();
    private long _lastMenuCheck;
    private IntPtr _lastFg;
    private long _prefetchAt;
    /// <summary>True while Start, search, the Alt+Tab / Task view switcher or a classic menu is in front.</summary>
    public volatile bool MenuActive;
    private const long HoldMs = 1500;
    /// <summary>Actions that fire on a 1.5 s hold. A tap action on the same button fires on release instead.</summary>
    public static readonly string[] HoldIds = { "MappingToggle", "OpenApp" };
    public static bool IsHold(string id) => Array.IndexOf(HoldIds, id) >= 0;
    private readonly Dictionary<string, long> _holdSince = new();
    /// <summary>Hold START: open (or close) the WheelDesk window.</summary>
    public event Action? OpenApp;
    private readonly Dictionary<string, long> _pressedAt = new();

    public Engine(HidInput hid, Settings settings, SynchronizationContext ui)
    {
        _hid = hid; _settings = settings; _ui = ui;
    }

    public void Apply(Settings s) { _settings = s; _prevWheel = double.NaN; _pedalLock.Clear(); _autoRest.Clear(); }

    public void Start()
    {
        _running = true;
        StartLoop();
    }

    private int _gen;
    /// <summary>Environment.TickCount64 at the last loop pass; the watchdog compares it with now.</summary>
    public long LoopMs = Environment.TickCount64;
    public long Loops;
    /// <summary>What the loop is doing right now (shown in the log when it stalls).</summary>
    public volatile string Step = "starting";

    private void StartLoop()
    {
        int gen = ++_gen;
        Interlocked.Exchange(ref LoopMs, Environment.TickCount64);
        _thread = new Thread(() => Loop(gen)) { IsBackground = true, Name = "WheelDesk engine " + gen, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>
    /// The loop is stuck inside a Windows call. Start a new loop thread; the old one quits as soon as
    /// that call returns. Everything held is released first.
    /// </summary>
    public void RestartLoop(string why)
    {
        Log.Warn($"Restarting the input loop: {why}");
        try { KeySender.ReleaseStuck(); } catch { }
        _heldKeys.Clear(); _down.Clear(); _altTabActive = false;
        StartLoop();
    }

    // ----- background jobs that can block (switching apps talks to other apps' windows) -----
    private System.Collections.Concurrent.BlockingCollection<Action> _jobs = new();
    private long _jobSince;
    public long JobBusyMs { get { long b = Interlocked.Read(ref _jobSince); return b == 0 ? 0 : Environment.TickCount64 - b; } }
    private int _jobGen;
    private void StartJobs()
    {
        var q = _jobs; int gen = ++_jobGen;
        new Thread(() =>
        {
            foreach (var a in q.GetConsumingEnumerable())
            {
                Interlocked.Exchange(ref _jobSince, Environment.TickCount64);
                try { a(); } catch (Exception ex) { Log.Throttled("job", "WARN ", "Background job failed: " + ex.Message); }
                finally { if (gen == _jobGen) Interlocked.Exchange(ref _jobSince, 0); }
            }
        }) { IsBackground = true, Name = "WheelDesk jobs " + gen }.Start();
    }
    private void RunJob(Action a)
    {
        if (_jobGen == 0) StartJobs();
        try { if (_jobs.Count < 4) _jobs.Add(a); } catch (InvalidOperationException) { }
    }
    /// <summary>A job is stuck in an app that stopped answering: start a fresh job thread.</summary>
    public void ResetJobs(string why)
    {
        Log.Warn("Background jobs restarted: " + why);
        var old = _jobs; _jobs = new(); Interlocked.Exchange(ref _jobSince, 0); StartJobs(); old.CompleteAdding();
    }

    private void Post(Action a) => _ui.Post(_ => a(), null);

    private void Loop(int gen)
    {
        Native.timeBeginPeriod(1);
        // Windows 11 ignores timeBeginPeriod for apps with no visible window (like a tray app), which
        // turns Sleep(4) into ~16 ms and makes the pointer stutter. A high-resolution waitable timer
        // keeps a steady 250 Hz regardless; fall back to Sleep on older Windows.
        IntPtr timer = Native.CreateWaitableTimerExW(IntPtr.Zero, null, 0x2 /*HIGH_RESOLUTION*/, 0x1F0003 /*TIMER_ALL_ACCESS*/);
        var devices = new Dictionary<string, DeviceState>();
        long last = _clock.ElapsedTicks;
        long seen = -1;
        try
        {
            while (_running && gen == _gen)
            {
                Interlocked.Exchange(ref LoopMs, Environment.TickCount64);
                Interlocked.Increment(ref Loops);
                Step = "waiting";
                // Idle: nothing pressed, nothing moving, no new reports for a second. Sleep until the wheel
                // sends something (or 100 ms pass for the housekeeping checks) instead of ticking 250 times a second.
                bool idle = _clock.ElapsedMilliseconds - _lastActiveMs > 1000 && !_altTabActive && _heldKeys.Count == 0;
                if (idle)
                {
                    _hid.InputArrived.WaitOne(100);
                }
                else if (timer != IntPtr.Zero)
                {
                    long due = -40_000; // 4 ms, relative, in 100 ns units
                    if (Native.SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) Native.WaitForSingleObject(timer, 50);
                    else Thread.Sleep(4);
                }
                else Thread.Sleep(4);
                long now = _clock.ElapsedTicks;
                double dt = Math.Clamp((now - last) / (double)Stopwatch.Frequency, 0.0005, 0.05);
                last = now;
                try
                {
                    Step = "reading input";
                    long v = _hid.Version;
                    if (v != seen)
                    {
                        seen = v;
                        _hid.SnapshotInto(devices); // copy only when a report actually changed something
                        _lastActiveMs = _clock.ElapsedMilliseconds;
                    }
                    else
                        foreach (var d in devices.Values)
                            if (d.Pressed.Count > 0) { _lastActiveMs = _clock.ElapsedMilliseconds; break; } // held D-pad keeps moving
                    Tick(devices, dt);
                }
                catch (Exception ex) { Log.Throttled("tick:" + ex.GetType().Name + ex.TargetSite?.Name, "ERROR", "Input loop error at '" + Step + "': " + ex); }
            }
        }
        catch (Exception ex) { Log.Error("Input loop crashed", ex); }
        finally
        {
            if (timer != IntPtr.Zero) Native.CloseHandle(timer);
            Native.timeEndPeriod(1);
            if (gen == _gen) ReleaseAll();
            else Log.Info($"Old input loop {gen} ended");
        }
    }

    // ---------- input lookup ----------
    private readonly List<DeviceState> _ordered = new();

    /// <summary>Devices with a D-pad (the wheel base) first, so "*" axes resolve to the base.</summary>
    private List<DeviceState> Ordered(Dictionary<string, DeviceState> devs)
    {
        _ordered.Clear();
        foreach (var d in devs.Values) if (d.HasHat) _ordered.Add(d);
        foreach (var d in devs.Values) if (!d.HasHat) _ordered.Add(d);
        return _ordered;
    }

    private static bool IsPressed(Dictionary<string, DeviceState> devs, InputRef? r)
    {
        if (r == null || string.IsNullOrEmpty(r.Control)) return false;
        if (Has(devs, r, r.Control)) return true;
        // buttons can list fallbacks, e.g. a D-pad that some firmware reports as a hat and some as buttons 5-8
        if (r.Alternatives != null && !r.AutoRest)
            foreach (var a in r.Alternatives) if (Has(devs, r, a)) return true;
        return false;
    }

    private static bool Has(Dictionary<string, DeviceState> devs, InputRef r, string ctl)
    {
        if (r.Device == "*") { foreach (var d in devs.Values) if (d.Pressed.Contains(ctl)) return true; return false; }
        return devs.TryGetValue(r.Device, out var dv) && dv.Pressed.Contains(ctl);
    }

    private double? AxisRaw(Dictionary<string, DeviceState> devs, InputRef? r)
    {
        if (r == null || string.IsNullOrEmpty(r.Control)) return null;
        if (r.Device == "*")
        {
            foreach (var d in Ordered(devs)) if (d.Axes.TryGetValue(r.Control, out var v)) return v;
            return null;
        }
        return devs.TryGetValue(r.Device, out var dev) && dev.Axes.TryGetValue(r.Control, out var x) ? x : null;
    }

    // ----- automatic pedal detection -----
    private readonly Dictionary<string, double> _autoRest = new();          // "dev|axis" -> 0 or 1 (NaN = not a pedal)
    private readonly Dictionary<InputRef, (string dev, string ctl)> _pedalLock = new();

    /// <summary>
    /// Pedal value with no calibration: candidate axes rest at one end (0 or 1). The first candidate
    /// that actually gets pressed is locked in for this action. Axes resting mid-range are ignored.
    /// </summary>
    private double AutoPedal(Dictionary<string, DeviceState> devs, InputRef r, double dead)
    {
        if (_pedalLock.TryGetValue(r, out var lk))
        {
            if (devs.TryGetValue(lk.dev, out var ld) && ld.Axes.TryGetValue(lk.ctl, out var lv))
                return Shape(Math.Abs(lv - _autoRest[lk.dev + "|" + lk.ctl]), dead);
            return 0;
        }
        var steering = _settings.Get("PointerX").Input;
        foreach (var ctl in new[] { r.Control }.Concat(r.Alternatives ?? new()))
        {
            foreach (var d in Ordered(devs))
            {
                if (!d.Axes.TryGetValue(ctl, out var v)) continue;
                if (steering != null && ctl == steering.Control && (steering.Device == "*" ? d == _ordered.FirstOrDefault(x => x.Axes.ContainsKey(ctl)) : d.Key == steering.Device)) continue;
                string key = d.Key + "|" + ctl;
                if (!_autoRest.TryGetValue(key, out var rest))
                {
                    rest = v < 0.2 ? 0 : v > 0.8 ? 1 : double.NaN;
                    _autoRest[key] = rest;
                }
                if (double.IsNaN(rest))
                {
                    // read mid-travel at first sight (pressed, or a glitch while plugging in): learn it once it rests
                    if (v < 0.03 || v > 0.97) { rest = v < 0.5 ? 0 : 1; _autoRest[key] = rest; Log.Info($"Pedal axis {ctl} on {d.Key} now resting at {rest}"); }
                    else continue;
                }
                double p = Math.Abs(v - rest);
                if (p > 0.3 && !_pedalLock.Values.Contains((d.Key, ctl)))
                {
                    _pedalLock[r] = (d.Key, ctl);
                    return Shape(p, dead);
                }
            }
        }
        return 0;
    }

    private static double Shape(double p, double dead) => p < dead ? 0 : Math.Min(1, (p - dead) / (1 - dead));

    /// <summary>Pedal style 0..1 value using learned rest/full positions.</summary>
    private double Pedal(Dictionary<string, DeviceState> devs, InputRef? r, double dead)
    {
        if (r is { AutoRest: true }) return AutoPedal(devs, r, dead);
        var raw = AxisRaw(devs, r);
        if (raw == null || r == null) return 0;
        double span = r.Full - r.Rest;
        if (Math.Abs(span) < 0.05) return 0;
        double p = Math.Clamp((raw.Value - r.Rest) / span, 0, 1);
        if (p < dead) return 0;
        return (p - dead) / (1 - dead);
    }

    // ---------- main tick ----------
    private void Tick(Dictionary<string, DeviceState> devs, double dt)
    {
        var s = _settings;
        long nowMs = _clock.ElapsedMilliseconds;

        // only the R3 turns WheelDesk on: with no allowed controller connected, everything stays idle
        // the R3 base reports ~1000 times a second while it's on in PC mode. A device that is still listed but silent
        // (powered off, Xbox mode, asleep) counts as not connected.
        bool none = devs.Count == 0 || _hid.MsSinceUsedReport > 3000;
        if (none != NoDevice)
        {
            NoDevice = none;
            Log.Info(none ? "No MOZA controller connected: idle" : "MOZA controller connected: active");
            Post(() => { DeviceConnected?.Invoke(!none); PauseStateChanged?.Invoke(); });
        }

        if (nowMs - _lastMenuCheck > 150)
        {
            _lastMenuCheck = nowMs; Step = "checking for menus";
            // the console highlight belongs to one window: hide it when another window comes to the front
            // (Task view, show desktop, Start, Alt+Tab, a new app)
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != _lastFg)
            {
                _lastFg = fg;
                if (Nav is { Active: true }) { Log.Trace("highlight hidden: another window came to the front"); Nav.Hide(); }
                if (s.IsConsole && !NoDevice) _prefetchAt = nowMs + 300; // scan the new window before the next D-pad press
            }
            if (_prefetchAt > 0 && nowMs >= _prefetchAt) { _prefetchAt = 0; Nav?.Prefetch(); }
            bool m = s.MenuMode && Foreground.IsMenuLike();
            if (m && Nav is { Active: true }) Nav.Hide();
            if (m != MenuActive) Log.Trace(m ? "menu opened (" + Foreground.Info().exe + ")" : "menu closed");
            MenuActive = m;
        }

        // auto pause check: 4 times a second (admin apps must be caught quickly), games once a second
        if (nowMs - _lastAutoCheck > 250 || KeySender.Blocked)
        {
            _lastAutoCheck = nowMs;
            Step = "checking for games and admin apps";
            CheckAutoPause(s, full: nowMs - _lastFullCheck > 1000);
            if (nowMs - _lastFullCheck > 1000) _lastFullCheck = nowMs;
        }

        // hold actions (pause toggle, open WheelDesk) work even while paused: hold their button for 1.5 s
        _holdRefs.Clear();
        foreach (var hid in HoldIds)
        {
            var href = s.Get(hid).Input;
            if (href != null) _holdRefs.Add(href);
            bool hdown = IsPressed(devs, href) && !LearningPaused;
            if (hdown && !_down.GetValueOrDefault(hid)) _holdSince[hid] = nowMs;
            if (hdown && _holdSince.GetValueOrDefault(hid, -1) >= 0 && nowMs - _holdSince[hid] >= HoldMs)
            {
                _holdSince[hid] = -1; // fire once per hold
                if (hid == "MappingToggle")
                {
                    UserPaused = !UserPaused;
                    Log.Info(UserPaused ? "Paused by holding the pause button" : "Resumed by holding the pause button");
                    Post(() => UserPauseToggled?.Invoke());
                    Post(() => PauseStateChanged?.Invoke());
                }
                else if (hid == "OpenApp") { Log.Info("Open WheelDesk (held)"); Post(() => OpenApp?.Invoke()); }
            }
            _down[hid] = hdown;
        }

        if (Paused)
        {
            if (!_wasPaused) ReleaseAll();
            _wasPaused = true;
            _prevWheel = double.NaN;
            return;
        }
        if (_wasPaused)
        {
            // don't fire actions for buttons that were already held when we resumed
            foreach (var b in s.Bindings) _down[b.Action] = IsPressed(devs, b.Input);
            _wasPaused = false;
        }

        // console mode has no pointer: the wheel scrolls instead
        bool layerScroll = s.IsConsole || IsPressed(devs, s.Get("LayerScroll").Input);
        bool layerVert = IsPressed(devs, s.Get("LayerVertical").Input);

        double mx = 0, my = 0, scroll = 0; // pixels / wheel units for this tick

        Step = "moving the pointer";
        // ----- steering -----
        var wheelRef = s.Get("PointerX").Input;
        var wheelRaw = AxisRaw(devs, wheelRef);
        if (wheelRaw != null && wheelRef != null)
        {
            double dir = wheelRef.Full >= wheelRef.Rest ? 1 : -1;
            double outVal; // pixels (or scroll units)
            if (s.WheelMode == "Velocity")
            {
                double span = Math.Max(0.02, Math.Abs(wheelRef.Full - wheelRef.Rest));
                double x = Math.Clamp((wheelRaw.Value - wheelRef.Rest) * dir / span, -1, 1);
                double ax = Math.Abs(x);
                double v = ax < s.WheelDeadzone ? 0 : (ax - s.WheelDeadzone) / (1 - s.WheelDeadzone);
                v = Math.Sign(x) * v * v;
                outVal = layerScroll ? v * s.ScrollSpeed * 360 * dt : v * s.WheelVelocitySpeed * dt;
            }
            else
            {
                double d = double.IsNaN(_prevWheel) ? 0 : (wheelRaw.Value - _prevWheel) * dir;
                if (Math.Abs(d) > 0.25) d = 0; // ignore wrap / reconnect jumps
                _prevWheel = wheelRaw.Value;
                double pct = d * 100;                            // % of the full rotation range
                double rate = Math.Abs(pct) / dt;                // %/s
                double accel = 1 + Math.Min(4, rate / 40) * Math.Clamp(s.WheelAccel, 0, 3); // faster turns go further
                outVal = layerScroll ? pct * s.ScrollSpeed * 24 : pct * s.WheelSensitivity * 10 * accel;
            }
            LiveSteer = Math.Clamp((wheelRaw.Value - wheelRef.Rest) * dir * 2, -1, 1);
            if (layerScroll) scroll -= outVal;          // turn right = scroll down
            else if (s.WheelMovesPointer || KeysOnDpad(s))
            {
                WheelPixels += Math.Abs(outVal);
                if (layerVert) my += outVal;            // turn right = pointer down
                else mx += outVal;
            }
        }

        // ----- pedals -----
        // physical pedals with their own tuning; swapping only changes the direction they move
        double gas = Pedal(devs, s.Get("PointerDown").Input, s.GasDeadzone);
        double brake = Pedal(devs, s.Get("PointerUp").Input, s.BrakeDeadzone);
        LiveGas = gas; LiveBrake = brake;

        // keyboard open: the pedals type. Gas = space, brake = backspace (held = repeat). They don't move the pointer then.
        if (OskVisible && s.PedalsTypeInKeyboard)
        {
            PedalKey(ref _gasKey, gas, nowMs, s, () => KeySender.TypeChar(' '), "space");
            PedalKey(ref _brakeKey, brake, nowMs, s, () => KeySender.Tap(new ushort[] { 0x08 }), "backspace");
            gas = 0; brake = 0;
        }
        else { _gasKey = -1; _brakeKey = -1; }

        // both pedals together = centre the pointer and flash it (once per press)
        if (s.BothPedalsCentre && s.PedalsMovePointer)
        {
            if (!_bothLatched && gas > 0.35 && brake > 0.35) { _bothLatched = true; CentrePointer(); }
            else if (_bothLatched && gas < 0.08 && brake < 0.08) _bothLatched = false;
        }
        if (_bothLatched) { gas = 0; brake = 0; }

        double gasPx = Math.Pow(gas, Math.Clamp(s.GasCurve, 1, 4)) * s.GasSpeed;
        double brakePx = Math.Pow(brake, Math.Clamp(s.BrakeCurve, 1, 4)) * s.BrakeSpeed;
        double downPx = s.SwapPedals ? brakePx : gasPx, upPx = s.SwapPedals ? gasPx : brakePx;
        LiveDown = s.SwapPedals ? brake : gas; LiveUp = s.SwapPedals ? gas : brake;
        double pedalPx = s.PedalsMovePointer || (KeysOnDpad(s) && !s.PedalsTypeInKeyboard) ? (downPx - upPx) * dt : 0;
        if (s.IsConsole) // pedals scroll in console mode (the "down" pedal scrolls down)
        {
            double dn = s.SwapPedals ? brake : gas, upv = s.SwapPedals ? gas : brake;
            scroll += (Math.Pow(upv, 2) - Math.Pow(dn, 2)) * s.ScrollSpeed * 360 * dt;
        }
        my += pedalPx;
        PedalPixels += Math.Abs(pedalPx);

        // ----- D-pad pointer (D-pad only / hybrid layouts) -----
        bool oskNavOn = (OskVisible && s.OskControllerNav) || _altTabActive || (s.MenuMode && MenuActive && !OskVisible);
        int ddx = 0, ddy = 0;
        if (s.DpadHorizontal && !oskNavOn)
            ddx = (IsPressed(devs, s.Get("Right").Input) ? 1 : 0) - (IsPressed(devs, s.Get("Left").Input) ? 1 : 0);
        if (s.DpadVertical && !oskNavOn)
            ddy = (IsPressed(devs, s.Get("Down").Input) ? 1 : 0) - (IsPressed(devs, s.Get("Up").Input) ? 1 : 0);
        if (ddx != 0 || ddy != 0)
        {
            if (_dpadSince < 0) _dpadSince = nowMs;
            double t = (nowMs - _dpadSince) / 1000.0;
            double ramp = Math.Max(0.05, s.DpadRamp);
            // starts slow (fine positioning with a tap), eases up to top speed while held
            double e = Math.Min(1, t / ramp); e = e * e;
            double start = Math.Min(s.DpadStartSpeed, s.DpadSpeed);
            double speed = start + (s.DpadSpeed - start) * e;
            double norm = ddx != 0 && ddy != 0 ? 0.7071 : 1;
            double px = speed * dt * norm;
            mx += ddx * px; my += ddy * px;
            if (ddx != 0) WheelPixels += Math.Abs(ddx * px);
            if (ddy != 0) PedalPixels += Math.Abs(ddy * px);
        }
        else _dpadSince = -1;
        bool pedalsTyping = OskVisible && s.PedalsTypeInKeyboard;
        double sd = pedalsTyping ? 0 : Pedal(devs, s.Get("ScrollDownAxis").Input, s.PedalDeadzone);
        double su = pedalsTyping ? 0 : Pedal(devs, s.Get("ScrollUpAxis").Input, s.PedalDeadzone);
        LiveScroll = su - sd;
        scroll += (su * su - sd * sd) * s.ScrollSpeed * 360 * dt;

        // ----- apply pointer -----
        if (mx != 0 || my != 0 || scroll != 0) _lastActiveMs = _clock.ElapsedMilliseconds;
        _remX += mx; _remY += my;
        int ix = (int)Math.Truncate(_remX), iy = (int)Math.Truncate(_remY);
        _remX -= ix; _remY -= iy;
        KeySender.MouseMove(ix, iy);
        if ((ix != 0 || iy != 0) && Nav is { Active: true }) Nav.Hide(); // driving the pointer ends console navigation

        _scrollAcc += scroll;
        if (scroll != 0 && Nav != null) { Nav.MarkDirty(); if (s.IsConsole) _prefetchAt = _clock.ElapsedMilliseconds + 400; } // the page moved: re-scan soon
        if (Math.Abs(_scrollAcc) >= 15)
        {
            int amt = (int)Math.Truncate(_scrollAcc);
            _scrollAcc -= amt;
            KeySender.Scroll(amt);
        }

        Step = "buttons";
        // ----- buttons -----
        // Context layers: while the on-screen keyboard is open "Osk*" actions win over others on the same button;
        // in menus (Start, search, Alt+Tab, right-click menus) "Menu*" actions win. E.g. A = left click normally,
        // A = select in the Start menu, A = Enter + close while typing.
        bool oskOn = OskVisible;
        bool menuOn = !oskOn && (_altTabActive || (s.MenuMode && MenuActive));
        _menuOn = menuOn;
        bool navOn = !oskOn && !menuOn && s.IsConsole;
        string? prio = oskOn ? "Osk" : menuOn ? "Menu" : navOn ? "Nav" : null;
        _consumed.Clear();
        // a physical press belongs to the action it triggered until it's let go: when B closes the keyboard,
        // the same press must not turn into a right click a moment later because the keyboard is gone
        if (_owner.Count > 0)
            foreach (var k in _owner.Keys.ToList())
                if (!IsPressed(devs, _owner[k].input)) _owner.Remove(k);
        foreach (var b in s.Bindings)
        {
            var def = Actions.ById[b.Action];
            if (def.Kind != ActionKind.Button || IsHold(b.Action) || b.Action is "LayerScroll" or "LayerVertical") continue;
            bool isDown = IsPressed(devs, b.Input);
            if (b.Action.StartsWith("Osk") && !oskOn) isDown = false;
            if (b.Action.StartsWith("Menu") && !menuOn) isDown = false;
            if ((b.Action.StartsWith("Nav") || b.Action.StartsWith("Con")) && !navOn) isDown = false;
            // D-pad directions that move the pointer don't also send arrow keys (except in menus / keyboard)
            if (!(menuOn || (oskOn && s.OskControllerNav)) &&
                ((s.DpadHorizontal && b.Action is "Left" or "Right") || (s.DpadVertical && b.Action is "Up" or "Down"))) isDown = false;
            if (prio != null && isDown && !InLayer(b.Action, prio) &&
                s.Bindings.Any(o => InLayer(o.Action, prio) && o.Input != null && o.Input.SameAs(b.Input))) isDown = false;
            string ikey = b.Input == null ? "" : b.Input.Device + "|" + b.Input.Control;
            if (isDown && _owner.TryGetValue(ikey, out var own) && own.action != b.Action) isDown = false;
            bool was = _down.GetValueOrDefault(b.Action);
            _down[b.Action] = isDown;

            // shares its button with the hold-to-pause toggle: act on a short tap (on release)
            if (b.Input != null && SharesHold(s, b.Input))
            {
                if (isDown && !was) _pressedAt[b.Action] = nowMs;
                else if (!isDown && was && nowMs - _pressedAt.GetValueOrDefault(b.Action) < HoldMs) { OnPress(b, def); OnRelease(b); }
                continue;
            }

            if (isDown && !was)
            {
                // one physical press triggers one thing per tick (e.g. A closing Alt+Tab must not also send Enter)
                string key = ikey;
                if (_consumed.Contains(key)) { _down[b.Action] = false; continue; }
                _owner[key] = (b.Action, b.Input!);
                if (OnPress(b, def)) _consumed.Add(key);
                _nextRepeat[b.Action] = nowMs + s.ArrowRepeatDelay;
            }
            else if (!isDown && was) OnRelease(b);
            else if (isDown && def.Repeat && nowMs >= _nextRepeat.GetValueOrDefault(b.Action))
            {
                _nextRepeat[b.Action] = nowMs + (long)(1000 / Math.Clamp(s.ArrowRepeatRate, 1, 40));
                OnRepeat(b);
            }
        }

        // Alt+Tab: let go of Alt (= switch) once the user stops; longer while steering it with the D-pad
        if (_altTabActive && nowMs - _altTabLast > (_altTabNav ? 4000 : 900)) EndAltTab();
    }

    private readonly List<InputRef> _holdRefs = new();
    private long _gasKey = -1, _brakeKey = -1; // next repeat time while a pedal is pressed (-1 = released)

    /// <summary>A pedal used as a key: press past halfway, release below a quarter; repeats like a held key.</summary>
    private void PedalKey(ref long next, double v, long nowMs, Settings s, Action send, string name)
    {
        if (next < 0)
        {
            if (v < 0.5) return;
            Log.Trace("pedal -> " + name);
            send();
            next = nowMs + s.ArrowRepeatDelay;
            _lastActiveMs = nowMs;
        }
        else if (v < 0.25) next = -1;
        else if (nowMs >= next)
        {
            send();
            next = nowMs + (long)(1000 / Math.Clamp(s.ArrowRepeatRate * 1.5, 1, 40));
            _lastActiveMs = nowMs;
        }
    }
    private bool SharesHold(Settings s, InputRef r)
    {
        foreach (var hr in _holdRefs) if (hr.SameAs(r)) return true;
        return false;
    }

    private bool OskNav(string action, out int dx, out int dy)
    {
        dx = dy = 0;
        if (!OskVisible || !_settings.OskControllerNav) return false;
        switch (action)
        {
            case "Up": dy = -1; return true;
            case "Down": dy = 1; return true;
            case "Left": dx = -1; return true;
            case "Right": dx = 1; return true;
        }
        return false;
    }

    /// <summary>
    /// The keyboard is open and the D-pad picks keys. In the D-pad pointer layout that would leave nothing to move
    /// the pointer, so the wheel and pedals take over until the keyboard closes.
    /// </summary>
    private bool KeysOnDpad(Settings s) => OskVisible && s.OskControllerNav && !s.IsConsole;

    private static bool InLayer(string action, string prio) =>
        prio == "Nav" ? action.StartsWith("Nav") || action.StartsWith("Con") : action.StartsWith(prio);

    private bool ConsoleNav() => Nav != null && _settings.IsConsole && !OskVisible && !_altTabActive && !_menuOn;

    public event Action? ModeChanged;

    private void NavMove(string dir)
    {
        switch (dir)
        {
            case "Up": Nav!.Move(0, -1); break;
            case "Down": Nav!.Move(0, 1); break;
            case "Left": Nav!.Move(-1, 0); break;
            case "Right": Nav!.Move(1, 0); break;
        }
    }

    private static readonly Dictionary<string, ushort> ArrowVk = new() { ["Up"] = 0x26, ["Down"] = 0x28, ["Left"] = 0x25, ["Right"] = 0x27 };

    /// <returns>true when the press was fully handled by a context action (alt-tab / keyboard).</returns>
    private bool OnPress(Binding b, ActionDef def)
    {
        Log.Trace($"press {b.Input?.Control} -> {b.Action}");
        Step = "action " + b.Action;
        if (OskNav(b.Action, out int nx, out int ny)) { Post(() => OskNavigate?.Invoke(nx, ny)); return true; }

        // steering the Alt+Tab switcher: D-pad moves, A picks, B cancels
        if (_altTabActive)
        {
            if (ArrowVk.TryGetValue(b.Action, out var vk)) { KeySender.Tap(new[] { vk }); _altTabLast = _clock.ElapsedMilliseconds; _altTabNav = true; return true; }
            if (b.Action is "MenuSelect" or "Enter" or "LeftClick") { EndAltTab(); return true; }
            if (b.Action is "MenuBack" or "Escape") { KeySender.Tap(new ushort[] { 0x1B }); EndAltTab(); return true; }
        }

        // console navigation: D-pad jumps between buttons / links in the app in front
        if (ConsoleNav() && ArrowVk.ContainsKey(b.Action)) { NavMove(b.Action); return true; }

        // anything that isn't console navigation (Task view, desktop, Start, Alt+Tab...) ends the highlight
        if (!InLayer(b.Action, "Nav") && b.Action is not ("ModeToggle" or "Up" or "Down" or "Left" or "Right")) Nav?.Hide();

        switch (b.Action)
        {
            case "NavSelect":
                if (Nav != null) Nav.Select(); else KeySender.Tap(new ushort[] { 0x0D });
                return true;
            case "ConPrevApp":
            case "ConNextApp":
            {
                Nav?.Hide();
                int dir = b.Action == "ConNextApp" ? 1 : -1;
                RunJob(() =>
                {
                    string? title = AppSwitcher.Step(dir);
                    if (title != null) Post(() => AppSwitched?.Invoke(title));
                    Nav?.Invalidate();
                });
                return true;
            }
            case "ModeToggle":
                Post(() => ModeChanged?.Invoke());
                return true;
            case "NavBack": KeySender.Tap(new ushort[] { 0x1B }); Nav?.Invalidate(); return true;
            case "LeftClick": Nav?.Hide(); KeySender.MouseFlags(Native.MOUSEEVENTF_LEFTDOWN); return false;
            case "RightClick": Nav?.Hide(); KeySender.MouseFlags(Native.MOUSEEVENTF_RIGHTDOWN); return false;
            case "MiddleClick": KeySender.MouseFlags(Native.MOUSEEVENTF_MIDDLEDOWN); return false;
            case "DoubleClick":
                for (int i = 0; i < 2; i++) { KeySender.MouseFlags(Native.MOUSEEVENTF_LEFTDOWN); KeySender.MouseFlags(Native.MOUSEEVENTF_LEFTUP); }
                return false;
            case "ScrollUpBtn": KeySender.Scroll(120); return false;
            case "ScrollDownBtn": KeySender.Scroll(-120); return false;
            case "KeyboardToggle": Post(() => ToggleKeyboard?.Invoke()); return true;
            case "Testpad": Post(() => OpenTestpad?.Invoke()); return true;
            case "FindPointer": CentrePointer(); return true;
            case "OskPress": Post(() => OskPress?.Invoke()); return true;
            case "OskSpace": KeySender.TypeChar(' '); return true;
            case "OskEnter": KeySender.Tap(new ushort[] { 0x0D }); Post(() => HideKeyboard?.Invoke()); return true;
            case "OskExit": KeySender.Tap(new ushort[] { 0x1B }); Post(() => HideKeyboard?.Invoke()); return true;
            case "AltTab":
            case "AltShiftTab":
                if (!_altTabActive) { KeySender.KeyDown(0x12); _altTabActive = true; _altTabNav = false; }
                if (b.Action == "AltShiftTab") KeySender.Tap(new ushort[] { 0x10, 0x09 });
                else KeySender.Tap(new ushort[] { 0x09 });
                _altTabLast = _clock.ElapsedMilliseconds;
                return true;
        }
        var keys = KeySender.Parse(Actions.IsCustom(b.Action) ? b.Keys : def.DefaultKeys);
        if (keys.Count == 0) return false;
        if (def.Repeat) { KeySender.Tap(keys); return b.Action.StartsWith("Menu") || b.Action.StartsWith("Osk"); }
        KeySender.ComboDown(keys);
        _heldKeys[b.Action] = keys;
        return b.Action.StartsWith("Menu") || b.Action.StartsWith("Osk") || b.Action.StartsWith("Con") || b.Action.StartsWith("Nav");
    }

    private void OnRepeat(Binding b)
    {
        if (OskNav(b.Action, out int nx, out int ny)) { Post(() => OskNavigate?.Invoke(nx, ny)); return; }
        if (_altTabActive && ArrowVk.TryGetValue(b.Action, out var avk)) { KeySender.Tap(new[] { avk }); _altTabLast = _clock.ElapsedMilliseconds; return; }
        if (ConsoleNav() && ArrowVk.ContainsKey(b.Action)) { NavMove(b.Action); return; }
        switch (b.Action)
        {
            case "ScrollUpBtn": KeySender.Scroll(120); return;
            case "ScrollDownBtn": KeySender.Scroll(-120); return;
            case "OskSpace": KeySender.TypeChar(' '); return;
        }
        var def = Actions.ById[b.Action];
        var keys = KeySender.Parse(Actions.IsCustom(b.Action) ? b.Keys : def.DefaultKeys);
        if (keys.Count > 0) KeySender.Tap(keys);
    }

    private void OnRelease(Binding b)
    {
        Log.Trace($"release {b.Input?.Control} -> {b.Action}");
        switch (b.Action)
        {
            case "LeftClick": KeySender.MouseFlags(Native.MOUSEEVENTF_LEFTUP); Post(() => Clicked?.Invoke()); return;
            case "RightClick": KeySender.MouseFlags(Native.MOUSEEVENTF_RIGHTUP); return;
            case "MiddleClick": KeySender.MouseFlags(Native.MOUSEEVENTF_MIDDLEUP); return;
        }
        if (_heldKeys.Remove(b.Action, out var keys)) KeySender.ComboUp(keys);
    }

    /// <summary>Moves the pointer to the centre of the monitor it's on and flashes rings around it.</summary>
    private void CentrePointer()
    {
        var scr = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).Bounds;
        var c = new System.Drawing.Point(scr.Left + scr.Width / 2, scr.Top + scr.Height / 2);
        System.Windows.Forms.Cursor.Position = c;
        _remX = _remY = 0;
        Post(() => FlashPointer?.Invoke(c));
    }

    private void EndAltTab()
    {
        if (!_altTabActive) return;
        KeySender.KeyUp(0x12);
        _altTabActive = false;
    }

    private void ReleaseAll()
    {
        foreach (var kv in _down.ToList())
        {
            if (!kv.Value) continue;
            switch (kv.Key)
            {
                case "LeftClick": KeySender.MouseFlags(Native.MOUSEEVENTF_LEFTUP); break;
                case "RightClick": KeySender.MouseFlags(Native.MOUSEEVENTF_RIGHTUP); break;
                case "MiddleClick": KeySender.MouseFlags(Native.MOUSEEVENTF_MIDDLEUP); break;
            }
            if (!IsHold(kv.Key)) _down[kv.Key] = false;
        }
        foreach (var k in _heldKeys.Values) KeySender.ComboUp(k);
        _heldKeys.Clear();
        EndAltTab();
        Nav?.Hide();
    }

    private long _lastFullCheck;
    private bool _adminPaused;

    private void CheckAutoPause(Settings s, bool full)
    {
        bool pause = false; string reason = "";
        if (!full)
        {
            // quick check between full ones: only the admin-app state can change the result here
            bool admin = Foreground.ForegroundIsElevated();
            if (admin == _adminPaused && !KeySender.Blocked) return;
        }
        try
        {
            if (Foreground.ForegroundIsElevated()) { pause = true; reason = Engine.AdminReason; }
        }
        catch { }
        if (!pause)
        try
        {
            if (s.PauseInFullscreenGames && Native.SHQueryUserNotificationState(out int st) == 0 && st == Native.QUNS_RUNNING_D3D_FULL_SCREEN)
            { pause = true; reason = "full-screen game"; }

            if (!pause && !string.IsNullOrWhiteSpace(s.PauseForApps))
            {
                var hwnd = Native.GetForegroundWindow();
                Native.GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid != 0)
                {
                    string exe = Foreground.Info().exe;
                    var list = s.PauseForApps.Split(new[] { ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (list.Any(a => a.Equals(exe, StringComparison.OrdinalIgnoreCase))) { pause = true; reason = exe; }
                }
            }
        }
        catch { }
        bool wasAdmin = _adminPaused;
        _adminPaused = reason == AdminReason;
        if (wasAdmin && !_adminPaused || (KeySender.Blocked && !_adminPaused))
        {
            // back in a normal app: undo anything Windows refused while the admin app was in front
            if (KeySender.Blocked) Log.Info("Windows refused input (admin app, lock screen or UAC prompt); released any stuck keys");
            KeySender.Blocked = false;
            KeySender.ReleaseStuck();
        }
        if (pause != AutoPaused || reason != AutoPauseReason)
        {
            Log.Info(pause ? $"Paused automatically: {reason} (foreground {Foreground.ForegroundExe()})" : $"Resumed (was paused for {AutoPauseReason})");
            AutoPaused = pause; AutoPauseReason = reason;
            Post(() => PauseStateChanged?.Invoke());
        }
    }

    /// <summary>State summary for logs and the diagnostic report.</summary>
    public string Describe() =>
        $"mode {_settings.NavMode}, layout {_settings.PointerLayout}, paused: user {UserPaused}, auto {AutoPaused} ({AutoPauseReason}), learning {LearningPaused}; " +
        $"keyboard {(OskVisible ? "open" : "closed")}, menu {MenuActive}, alt-tab {_altTabActive}, held keys {_heldKeys.Count}, step '{Step}', " +
        $"loop {Environment.TickCount64 - Interlocked.Read(ref LoopMs)} ms ago, loops {Interlocked.Read(ref Loops)}, input blocked {KeySender.Blocked}";

    public void Dispose()
    {
        _running = false;
        _thread?.Join(500);
    }
}
