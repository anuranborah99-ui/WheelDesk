using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WheelDesk;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\WheelDesk.SingleInstance", out bool first);
        if (!first && args.Contains("--restart"))
        {
            // restarting as administrator: wait for the old instance to close
            try { first = mutex.WaitOne(10000); } catch (AbandonedMutexException) { first = true; }
        }
        if (!first)
        {
            MessageBox.Show("WheelDesk is already running – look for the steering-wheel icon in the tray (^ next to the clock).", "WheelDesk");
            return;
        }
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
