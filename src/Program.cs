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
        if (!first)
        {
            MessageBox.Show("WheelDesk is already running – look for the steering-wheel icon in the tray (^ next to the clock).", "WheelDesk");
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            MessageBox.Show("WheelDesk hit an error:\n\n" + e.Exception.Message, "WheelDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        try
        {
            Application.Run(new TrayApp(startHidden: args.Contains("--tray")));
        }
        catch (Exception ex)
        {
            MessageBox.Show("WheelDesk could not start:\n\n" + ex, "WheelDesk", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
