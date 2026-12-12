using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace WheelDesk;

/// <summary>
/// Jumps straight to the previous / next open app (console-mode paddles) without showing Alt+Tab or Task view.
/// The order is taken when you start switching and kept while you keep pressing, so you can walk through
/// every app instead of bouncing between the last two.
/// </summary>
public static class AppSwitcher
{
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr l);
    private delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr h);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);

    private static List<IntPtr> _order = new();
    private static int _idx;
    private static long _lastMs;
    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();

    /// <summary>Moves dir (+1 next, -1 previous) through the open apps. Returns the new app's title, or null.</summary>
    public static string? Step(int dir)
    {
        long now = Clock.ElapsedMilliseconds;
        if (now - _lastMs > 1500 || _order.Count == 0) { _order = Windows(); _idx = 0; }
        _lastMs = now;
        if (_order.Count < 2) return null;

        for (int tries = 0; tries < _order.Count; tries++)
        {
            _idx = ((_idx + dir) % _order.Count + _order.Count) % _order.Count;
            var h = _order[_idx];
            if (!IsWindowVisible(h)) continue; // closed meanwhile
            Activate(h);
            return Title(h);
        }
        return null;
    }

    private static void Activate(IntPtr h)
    {
        if (IsIconic(h)) ShowWindow(h, 9 /*SW_RESTORE*/);
        // Windows only lets the thread that owns the foreground change it, so briefly share its input state
        IntPtr fg = Native.GetForegroundWindow();
        uint fgThread = Native.GetWindowThreadProcessId(fg, out _);
        uint me = GetCurrentThreadId();
        bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
        try
        {
            SetForegroundWindow(h);
            BringWindowToTop(h);
        }
        finally { if (attached) AttachThreadInput(me, fgThread, false); }
    }

    private static string Title(IntPtr h)
    {
        var sb = new StringBuilder(256);
        GetWindowText(h, sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>Windows that Alt+Tab would show, front to back.</summary>
    private static List<IntPtr> Windows()
    {
        var list = new List<IntPtr>();
        int ownPid = Environment.ProcessId;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            int ex = GetWindowLong(h, -20 /*GWL_EXSTYLE*/);
            bool tool = (ex & 0x80) != 0, appWindow = (ex & 0x40000) != 0;
            if (tool && !appWindow) return true;
            if (GetWindow(h, 4 /*GW_OWNER*/) != IntPtr.Zero && !appWindow) return true;
            if (DwmGetWindowAttribute(h, 14 /*DWMWA_CLOAKED*/, out int cloaked, 4) == 0 && cloaked != 0) return true;
            if (Title(h).Length == 0) return true;
            Native.GetWindowThreadProcessId(h, out uint pid);
            if (pid == ownPid) return true;
            list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }
}
