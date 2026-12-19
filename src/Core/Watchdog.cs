using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WheelDesk;

/// <summary>
/// Checks once a second that every part of WheelDesk is still alive: the raw input thread, the input loop,
/// console navigation, background jobs and the UI thread. A stuck part is logged with what it was doing,
/// and the input parts are restarted so the wheel keeps working. Also writes a short status line to the log
/// every few minutes.
/// </summary>
public sealed class Watchdog : IDisposable
{
    private readonly HidInput _hid;
    private readonly Engine _engine;
    private readonly Navigator _nav;
    private readonly SynchronizationContext _ui;
    private readonly Func<Settings> _settings;
    private volatile bool _running = true;
    private long _uiPing, _uiPong;
    private readonly Stopwatch _up = Stopwatch.StartNew();
    private long _lastStatus;
    private string _lastDevices = "";
    private bool _engineWarned, _uiWarned;
    private int _hidRestarts, _engineRestarts;

    /// <summary>Raised (UI thread) when a part had to be restarted: the tray shows a short notice.</summary>
    public event Action<string>? Recovered;

    public Watchdog(HidInput hid, Engine engine, Navigator nav, SynchronizationContext ui, Func<Settings> settings)
    {
        _hid = hid; _engine = engine; _nav = nav; _ui = ui; _settings = settings;
        new Thread(Loop) { IsBackground = true, Name = "WheelDesk watchdog", Priority = ThreadPriority.AboveNormal }.Start();
    }

    private void Loop()
    {
        Thread.Sleep(3000); // let start-up finish
        while (_running)
        {
            try { Check(); } catch (Exception ex) { Log.Throttled("watchdog", "ERROR", "Watchdog: " + ex.Message); }
            Thread.Sleep(1000);
        }
    }

    private long _lastCheck;
    private readonly System.Collections.Generic.Queue<long> _restarts = new();

    /// <summary>At most 6 automatic restarts in 10 minutes, so a deeper problem can't cause a restart loop.</summary>
    private bool MayRestart(long now)
    {
        while (_restarts.Count > 0 && now - _restarts.Peek() > 600_000) _restarts.Dequeue();
        if (_restarts.Count >= 6) { Log.Throttled("norestart", "WARN ", "Too many restarts in 10 minutes, not restarting again for now", 60000); return false; }
        _restarts.Enqueue(now);
        return true;
    }

    private void Check()
    {
        long now = Environment.TickCount64;
        long gap = _lastCheck == 0 ? 0 : now - _lastCheck;
        _lastCheck = now;
        if (gap > 3000)
        {
            // the PC was asleep or everything was frozen: give the threads a moment before judging them
            Log.Info($"Watchdog was away for {gap} ms (sleep, hibernate or a system freeze)");
            _hid.ResetPing();
            Interlocked.Exchange(ref _uiPing, 0); Interlocked.Exchange(ref _uiPong, 0);
            Interlocked.Exchange(ref _engine.LoopMs, now);
            return;
        }

        // raw input thread
        if (!_hid.Ping(out long lag) && MayRestart(now))
        {
            Log.Warn($"Raw input thread hasn't answered for {lag} ms");
            Log.Info("Recent events:" + Environment.NewLine + Log.RecentEvents());
            _hid.Restart($"no answer for {lag} ms");
            _hidRestarts++;
            Notify("Wheel input was stuck and has been restarted.");
        }

        // input loop
        long loopAge = now - Interlocked.Read(ref _engine.LoopMs);
        if (loopAge > 2000 && !_engineWarned)
        {
            _engineWarned = true;
            Log.Warn($"Input loop stalled for {loopAge} ms while '{_engine.Step}'. Foreground: {Foreground.ForegroundExe()}");
            Log.Info("Recent events:" + Environment.NewLine + Log.RecentEvents());
        }
        if (loopAge > 4000 && MayRestart(now))
        {
            _engine.RestartLoop($"stalled {loopAge} ms while '{_engine.Step}'");
            _engineRestarts++;
            _engineWarned = false;
            Notify("The pointer was stuck and has been restarted.");
        }
        else if (loopAge < 500 && _engineWarned) { _engineWarned = false; Log.Info("Input loop running again"); }

        // console navigation and app switching talk to other apps, which can hang
        if (_nav.BusyMs > 5000) _nav.Reset($"the app in front didn't answer for {_nav.BusyMs} ms ({Foreground.ForegroundExe()})");
        if (_engine.JobBusyMs > 5000) _engine.ResetJobs($"app switching didn't finish in {_engine.JobBusyMs} ms");

        // UI thread (keyboard, notices, settings). The wheel doesn't need it, but a hang here is worth knowing.
        long sent = Interlocked.Read(ref _uiPing), got = Interlocked.Read(ref _uiPong);
        if (got >= sent)
        {
            Interlocked.Exchange(ref _uiPing, now);
            _ui.Post(_ => Interlocked.Exchange(ref _uiPong, now), null);
            if (_uiWarned) { _uiWarned = false; Log.Info("Window thread responding again"); }
        }
        else if (now - sent > 5000 && !_uiWarned)
        {
            _uiWarned = true;
            Log.Warn($"Window thread (keyboard, settings, notices) not responding for {now - sent} ms");
        }

        // device list changes and a status line every 5 minutes
        string devs = _hid.Describe();
        string devKeys = string.Join(",", devs.Split('\n').Select(l => l.Trim().Split(' ').FirstOrDefault()));
        if (devKeys != _lastDevices) { _lastDevices = devKeys; Log.Info("Controllers:" + Environment.NewLine + devs); }
        if (now - _lastStatus > 300_000)
        {
            _lastStatus = now;
            Log.Info(Status());
            Log.Debug("Controllers:" + Environment.NewLine + devs);
        }
    }

    private void Notify(string text) => _ui.Post(_ => Recovered?.Invoke(text), null);

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetGuiResources(IntPtr process, int flags);

    public string Status()
    {
        int gdi = 0, user = 0;
        try { var h = Process.GetCurrentProcess().Handle; gdi = GetGuiResources(h, 0); user = GetGuiResources(h, 1); } catch { }
        if (gdi > 5000 || user > 5000) Log.Throttled("gdi", "WARN ", $"Many window resources in use: GDI {gdi}, USER {user}", 600000);
        var p = Process.GetCurrentProcess();
        return $"Status: up {_up.Elapsed:d\\.hh\\:mm\\:ss}, {_engine.Describe()}; reports {_hid.Reports}, last report {_hid.MsSinceReport} ms ago; " +
               $"restarts: input {_hidRestarts}, loop {_engineRestarts}; memory {p.WorkingSet64 / 1048576} MB, threads {p.Threads.Count}, handles {p.HandleCount}, GDI {gdi}, USER {user}; " +
               $"foreground {Foreground.ForegroundExe()}";
    }

    /// <summary>Everything useful for a bug report, as plain text.</summary>
    public string Report()
    {
        var sb = new StringBuilder();
        var s = _settings();
        sb.AppendLine($"WheelDesk {Application.ProductVersion}");
        sb.AppendLine($"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"Windows: {Environment.OSVersion.VersionString} ({System.Runtime.InteropServices.RuntimeInformation.OSDescription}), 64-bit {Environment.Is64BitOperatingSystem}");
        sb.AppendLine($"Running as administrator: {Foreground.SelfElevated}");
        sb.AppendLine($"Exe: {Environment.ProcessPath}");
        sb.AppendLine();
        sb.AppendLine(Status());
        sb.AppendLine();
        sb.AppendLine("Controllers:");
        sb.AppendLine(_hid.Describe());
        sb.AppendLine($"Allowed extra: {string.Join(", ", s.AllowedDevices)}; blocked: {string.Join(", ", s.BlockedDevices)}");
        sb.AppendLine();
        sb.AppendLine("Screens:");
        foreach (var sc in Screen.AllScreens) sb.AppendLine($"  {sc.DeviceName} {sc.Bounds} primary {sc.Primary}");
        sb.AppendLine();
        sb.AppendLine($"Options: auto keyboard {s.AutoKeyboard}, menus {s.MenuMode}, pause in full-screen games {s.PauseInFullscreenGames}, pause apps '{s.PauseForApps}', " +
                      $"wheel mode {s.WheelMode}, swap pedals {s.SwapPedals}, settings version {s.Version}");
        sb.AppendLine();
        sb.AppendLine("Recent events:");
        sb.AppendLine(Log.RecentEvents());
        return sb.ToString();
    }

    public void Dispose() => _running = false;
}
