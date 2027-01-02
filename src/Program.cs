using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WheelDesk;

internal static class Program
{
    /// <summary>Signalled by a newly started WheelDesk to ask the running one to exit.</summary>
    public const string ExitEventName = @"Local\WheelDesk.Exit";

    private static bool ReplaceRunning(Mutex mutex)
    {
        Log.Info("Another WheelDesk is running: asking it to close");
        // 1.4.0 and later exit cleanly when asked
        try
        {
            using var ev = EventWaitHandle.OpenExisting(ExitEventName);
            ev.Set();
            if (Owns(mutex, 5000)) return true;
        }
        catch (WaitHandleCannotBeOpenedException) { /* older copy: no exit event */ }
        catch (Exception ex) { Log.Warn("Exit request failed: " + ex.Message); }

        // older copies: end the process
        int me = Environment.ProcessId;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("WheelDesk"))
        {
            if (p.Id == me) continue;
            try { p.Kill(); p.WaitForExit(3000); Log.Info($"Closed the previous WheelDesk (pid {p.Id})"); }
            catch (Exception ex) { Log.Warn($"Couldn't close WheelDesk pid {p.Id}: {ex.Message}"); }
        }
        return Owns(mutex, 3000);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct PowerThrottling { public uint Version, ControlMask, StateMask; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PowerThrottling info, int size);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool SetPriorityClass(IntPtr process, uint cls);

    /// <summary>
    /// Windows 11 puts background tray apps into "efficiency mode" (slow cores, coarse timers) after a while,
    /// which made the first button press after a pause feel late. Opt out: WheelDesk is an input device.
    /// </summary>
    private static void NoThrottling()
    {
        try
        {
            var p = new PowerThrottling { Version = 1, ControlMask = 0x1 | 0x4 /*EXECUTION_SPEED | IGNORE_TIMER_RESOLUTION*/, StateMask = 0 };
            SetProcessInformation(GetCurrentProcess(), 4 /*ProcessPowerThrottling*/, ref p, System.Runtime.InteropServices.Marshal.SizeOf<PowerThrottling>());
            SetPriorityClass(GetCurrentProcess(), 0x8000 /*ABOVE_NORMAL_PRIORITY_CLASS*/);
        }
        catch (Exception ex) { Log.Warn("Couldn't turn off power throttling: " + ex.Message); }
    }

    private static bool Owns(Mutex mutex, int ms)
    {
        try { return mutex.WaitOne(ms); } catch (AbandonedMutexException) { return true; }
    }

    [STAThread]
    private static void Main(string[] args)
    {
        Guard.Start();
        NativeLibs.Register();
        if (args.Length == 3 && args[0] == Elevation.SetupArg) { Environment.ExitCode = Elevation.Setup(args[1], args[2]); return; }
        if (args.Length == 2 && args[0] == "--selftest") { Environment.ExitCode = SelfTest.Run(args[1]); return; }
        using var mutex = new Mutex(true, @"Local\WheelDesk.SingleInstance", out bool first);
        if (!first && args.Contains("--restart"))
        {
            // restarting as administrator: wait for the old instance to close
            try { first = mutex.WaitOne(10000); } catch (AbandonedMutexException) { first = true; }
        }
        if (!first)
        {
            // another WheelDesk (an older copy, or this one started twice) is running: close it and take over
            first = ReplaceRunning(mutex);
            if (!first)
            {
                // The running copy is the administrator one and this is its update: Windows asks once, then it takes over.
                if (!Elevation.IsElevated && Elevation.UpdateWaiting(out _) && Elevation.RestartElevated()) return;
                MessageBox.Show("Another WheelDesk is running and couldn't be closed (it may be running as administrator). " +
                                "Exit it from its tray icon, then start this one again.", "WheelDesk");
                return;
            }
        }
        KeySender.ReleaseStuck(); // anything the old copy was holding
        NoThrottling();
        System.Threading.Tasks.Task.Run(Elevation.RefreshSafeCopy);
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        // errors in windows are logged and the app carries on; no message box that would pile up
        Application.ThreadException += (_, e) => Log.Error("Window error", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { Log.Error("Crash", e.ExceptionObject as Exception); Log.Flush(); };
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("Background task error", e.Exception); e.SetObserved(); };
        try
        {
            Application.Run(new TrayApp(startHidden: args.Contains("--tray") || args.Contains("--restart")));
        }
        catch (Exception ex)
        {
            Log.Error("Could not start", ex); Log.Flush();
            MessageBox.Show("WheelDesk could not start:\n\n" + ex, "WheelDesk", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
