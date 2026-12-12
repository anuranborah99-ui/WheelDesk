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
    public string AutoPauseReason { get; private set; } = "";
    public bool Paused => UserPaused || AutoPaused || LearningPaused;

    public event Action? ToggleKeyboard;
    public event Action<int, int>? OskNavigate;
    public event Action? OskPress;
    public event Action? PauseStateChanged;

    // per-action runtime state
    private readonly Dictionary<string, bool> _down = new();
    private readonly Dictionary<string, long> _nextRepeat = new();
    private readonly Dictionary<string, List<ushort>> _heldKeys = new();
    private double _prevWheel = double.NaN;
    private double _remX, _remY, _scrollAcc;
    private bool _altTabActive;
    private long _altTabLast;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private long _lastAutoCheck;
    private bool _wasPaused;

    public Engine(HidInput hid, Settings settings, SynchronizationContext ui)
    {
        _hid = hid; _settings = settings; _ui = ui;
    }

    public void Apply(Settings s) { _settings = s; _prevWheel = double.NaN; }

    public void Start()
    {
        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "WheelDesk engine", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    private void Post(Action a) => _ui.Post(_ => a(), null);

    private void Loop()
    {
        Native.timeBeginPeriod(1);
        var devices = new Dictionary<string, DeviceState>();
        long last = _clock.ElapsedTicks;
        try
        {
            while (_running)
            {
                Thread.Sleep(4);
                long now = _clock.ElapsedTicks;
                double dt = Math.Clamp((now - last) / (double)Stopwatch.Frequency, 0.0005, 0.05);
                last = now;
                try
                {
                    _hid.SnapshotInto(devices);
                    Tick(devices, dt);
                }
                catch (Exception ex) { Debug.WriteLine(ex); }
            }
        }
        finally { Native.timeEndPeriod(1); ReleaseAll(); }
    }

    // ---------- input lookup ----------
    private static bool IsPressed(Dictionary<string, DeviceState> devs, InputRef? r)
    {
        if (r == null || string.IsNullOrEmpty(r.Control)) return false;
        if (r.Device == "*") return devs.Values.Any(d => d.Pressed.Contains(r.Control));
        return devs.TryGetValue(r.Device, out var d) && d.Pressed.Contains(r.Control);
    }

    private static double? AxisRaw(Dictionary<string, DeviceState> devs, InputRef? r)
    {
        if (r == null || string.IsNullOrEmpty(r.Control)) return null;
        if (r.Device == "*")
        {
            foreach (var d in devs.Values) if (d.Axes.TryGetValue(r.Control, out var v)) return v;
            return null;
        }
        return devs.TryGetValue(r.Device, out var dev) && dev.Axes.TryGetValue(r.Control, out var x) ? x : null;
    }

    /// <summary>Pedal style 0..1 value using learned rest/full positions.</summary>
    private static double Pedal(Dictionary<string, DeviceState> devs, InputRef? r, double dead)
    {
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

        // auto pause check once a second
        if (nowMs - _lastAutoCheck > 1000)
        {
            _lastAutoCheck = nowMs;
            CheckAutoPause(s);
        }

        // the pause toggle works even while paused
        bool toggleDown = IsPressed(devs, s.Get("MappingToggle").Input) && !LearningPaused;
        if (toggleDown && !_down.GetValueOrDefault("MappingToggle"))
        {
            UserPaused = !UserPaused;
            Post(() => PauseStateChanged?.Invoke());
        }
        _down["MappingToggle"] = toggleDown;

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

        bool layerScroll = IsPressed(devs, s.Get("LayerScroll").Input);
        bool layerVert = IsPressed(devs, s.Get("LayerVertical").Input);

        double mx = 0, my = 0, scroll = 0; // pixels / wheel units for this tick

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
                double accel = 1 + Math.Min(3, rate / 40);       // faster turns go further
                outVal = layerScroll ? pct * s.ScrollSpeed * 24 : pct * s.WheelSensitivity * 10 * accel;
            }
            if (layerScroll) scroll -= outVal;          // turn right = scroll down
            else if (layerVert) my += outVal;           // turn right = pointer down
            else mx += outVal;
        }

        // ----- pedals -----
        my += Pedal(devs, s.Get("PointerDown").Input, s.PedalDeadzone) is var pd && pd > 0 ? s.PedalSpeed * pd * pd * dt : 0;
        my -= Pedal(devs, s.Get("PointerUp").Input, s.PedalDeadzone) is var pu && pu > 0 ? s.PedalSpeed * pu * pu * dt : 0;
        double sd = Pedal(devs, s.Get("ScrollDownAxis").Input, s.PedalDeadzone);
        double su = Pedal(devs, s.Get("ScrollUpAxis").Input, s.PedalDeadzone);
        scroll += (su * su - sd * sd) * s.ScrollSpeed * 360 * dt;

        // ----- apply pointer -----
        _remX += mx; _remY += my;
        int ix = (int)Math.Truncate(_remX), iy = (int)Math.Truncate(_remY);
        _remX -= ix; _remY -= iy;
        KeySender.MouseMove(ix, iy);

        _scrollAcc += scroll;
        if (Math.Abs(_scrollAcc) >= 15)
        {
            int amt = (int)Math.Truncate(_scrollAcc);
            _scrollAcc -= amt;
            KeySender.Scroll(amt);
        }

        // ----- buttons -----
        foreach (var b in s.Bindings)
        {
            var def = Actions.ById[b.Action];
            if (def.Kind != ActionKind.Button || b.Action is "MappingToggle" or "LayerScroll" or "LayerVertical") continue;
            bool isDown = IsPressed(devs, b.Input);
            bool was = _down.GetValueOrDefault(b.Action);
            _down[b.Action] = isDown;

            if (isDown && !was) { OnPress(b, def); _nextRepeat[b.Action] = nowMs + 400; }
            else if (!isDown && was) OnRelease(b);
            else if (isDown && def.Repeat && nowMs >= _nextRepeat.GetValueOrDefault(b.Action))
            {
                _nextRepeat[b.Action] = nowMs + 60;
                OnRepeat(b);
            }
        }

        // Alt+Tab: let go of Alt once the user stops tapping
        if (_altTabActive && nowMs - _altTabLast > 900) EndAltTab();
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

    private void OnPress(Binding b, ActionDef def)
    {
        if (OskNav(b.Action, out int nx, out int ny)) { Post(() => OskNavigate?.Invoke(nx, ny)); return; }
        switch (b.Action)
        {
            case "LeftClick":
                if (_altTabActive) { EndAltTab(); return; }
                KeySender.MouseFlags(Native.MOUSEEVENTF_LEFTDOWN); return;
            case "RightClick": KeySender.MouseFlags(Native.MOUSEEVENTF_RIGHTDOWN); return;
            case "MiddleClick": KeySender.MouseFlags(Native.MOUSEEVENTF_MIDDLEDOWN); return;
            case "DoubleClick":
                for (int i = 0; i < 2; i++) { KeySender.MouseFlags(Native.MOUSEEVENTF_LEFTDOWN); KeySender.MouseFlags(Native.MOUSEEVENTF_LEFTUP); }
                return;
            case "ScrollUpBtn": KeySender.Scroll(120); return;
            case "ScrollDownBtn": KeySender.Scroll(-120); return;
            case "KeyboardToggle": Post(() => ToggleKeyboard?.Invoke()); return;
            case "OskPress": if (OskVisible) Post(() => OskPress?.Invoke()); return;
            case "AltTab":
            case "AltShiftTab":
                if (!_altTabActive) { KeySender.KeyDown(0x12); _altTabActive = true; }
                if (b.Action == "AltShiftTab") KeySender.Tap(new ushort[] { 0x10, 0x09 });
                else KeySender.Tap(new ushort[] { 0x09 });
                _altTabLast = _clock.ElapsedMilliseconds;
                return;
            case "Enter" when _altTabActive:
                EndAltTab(); return;
        }
        var keys = KeySender.Parse(Actions.IsCustom(b.Action) ? b.Keys : def.DefaultKeys);
        if (keys.Count == 0) return;
        if (def.Repeat) { KeySender.Tap(keys); return; }
        KeySender.ComboDown(keys);
        _heldKeys[b.Action] = keys;
    }

    private void OnRepeat(Binding b)
    {
        if (OskNav(b.Action, out int nx, out int ny)) { Post(() => OskNavigate?.Invoke(nx, ny)); return; }
        switch (b.Action)
        {
            case "ScrollUpBtn": KeySender.Scroll(120); return;
            case "ScrollDownBtn": KeySender.Scroll(-120); return;
        }
        var def = Actions.ById[b.Action];
        var keys = KeySender.Parse(Actions.IsCustom(b.Action) ? b.Keys : def.DefaultKeys);
        if (keys.Count > 0) KeySender.Tap(keys);
    }

    private void OnRelease(Binding b)
    {
        switch (b.Action)
        {
            case "LeftClick": KeySender.MouseFlags(Native.MOUSEEVENTF_LEFTUP); return;
            case "RightClick": KeySender.MouseFlags(Native.MOUSEEVENTF_RIGHTUP); return;
            case "MiddleClick": KeySender.MouseFlags(Native.MOUSEEVENTF_MIDDLEUP); return;
        }
        if (_heldKeys.Remove(b.Action, out var keys)) KeySender.ComboUp(keys);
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
            if (kv.Key != "MappingToggle") _down[kv.Key] = false;
        }
        foreach (var k in _heldKeys.Values) KeySender.ComboUp(k);
        _heldKeys.Clear();
        EndAltTab();
    }

    private void CheckAutoPause(Settings s)
    {
        bool pause = false; string reason = "";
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
                    string exe = Process.GetProcessById((int)pid).ProcessName + ".exe";
                    var list = s.PauseForApps.Split(new[] { ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (list.Any(a => a.Equals(exe, StringComparison.OrdinalIgnoreCase))) { pause = true; reason = exe; }
                }
            }
        }
        catch { }
        if (pause != AutoPaused || reason != AutoPauseReason)
        {
            AutoPaused = pause; AutoPauseReason = reason;
            Post(() => PauseStateChanged?.Invoke());
        }
    }

    public void Dispose()
    {
        _running = false;
        _thread?.Join(500);
    }
}
