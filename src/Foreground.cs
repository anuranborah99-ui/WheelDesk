using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace WheelDesk;

/// <summary>Cheap checks about the window in front (no full process snapshots).</summary>
public static class Foreground
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder buf, int max);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint threadId, ref GUITHREADINFO info);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder buf, ref int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO
    {
        public int cbSize; public uint flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public RECT rcCaret;
    }
    private const uint GUI_INMENUMODE = 0x4, GUI_POPUPMENUMODE = 0x10;

    private static IntPtr _cachedHwnd;
    private static string _cachedExe = "", _cachedClass = "";

    public static string ClassOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        GetClassName(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static string ExeOf(uint pid)
    {
        IntPtr h = OpenProcess(0x1000 /*PROCESS_QUERY_LIMITED_INFORMATION*/, false, pid);
        if (h == IntPtr.Zero) return "";
        try
        {
            var sb = new StringBuilder(1024); int n = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref n) ? Path.GetFileName(sb.ToString()) : "";
        }
        finally { Native.CloseHandle(h); }
    }

    public static (string exe, string cls) Info()
    {
        var hwnd = Native.GetForegroundWindow();
        if (hwnd != _cachedHwnd)
        {
            _cachedHwnd = hwnd;
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            _cachedExe = pid != 0 ? ExeOf(pid) : "";
            _cachedClass = ClassOf(hwnd);
        }
        return (_cachedExe, _cachedClass);
    }

    /// <summary>Start menu, Windows search, Alt+Tab / Task view, notification and quick-settings flyouts, classic menus.</summary>
    public static bool IsMenuLike()
    {
        try
        {
            var (exe, cls) = Info();
            string e = exe.ToLowerInvariant();
            if (e is "startmenuexperiencehost.exe" or "searchhost.exe" or "searchapp.exe" or "shellexperiencehost.exe") return true;
            if (cls is "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" or "TaskSwitcherWnd" or "#32768") return true;
            var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
            if (GetGUIThreadInfo(0, ref info) && (info.flags & (GUI_INMENUMODE | GUI_POPUPMENUMODE)) != 0) return true;
        }
        catch { }
        return false;
    }
}

/// <summary>
/// Watches keyboard focus with UI Automation: when a text box gets focus the on-screen keyboard opens,
/// and when focus moves to something that isn't a text box it closes again (only if it opened by itself).
/// Runs on its own MTA thread as UI Automation recommends.
/// </summary>
public sealed class FocusWatcher : IDisposable
{
    private readonly Action<bool> _onTextFocus; // true = a text box got focus, false = something else did
    private Thread? _thread;
    private System.Windows.Automation.AutomationFocusChangedEventHandler? _handler;
    private readonly int _ownPid = Environment.ProcessId;

    public FocusWatcher(Action<bool> onTextFocus) { _onTextFocus = onTextFocus; }

    public void Start()
    {
        _thread = new Thread(() =>
        {
            try
            {
                _handler = OnFocus;
                System.Windows.Automation.Automation.AddAutomationFocusChangedEventHandler(_handler);
            }
            catch { /* UI Automation unavailable: auto keyboard just won't trigger */ }
        }) { IsBackground = true, Name = "WheelDesk focus watcher" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    private void OnFocus(object? sender, System.Windows.Automation.AutomationFocusChangedEventArgs e)
    {
        try
        {
            if (sender is not System.Windows.Automation.AutomationElement el) return;
            var cur = el.Current;
            if (cur.ProcessId == _ownPid) return; // our own windows (keyboard, settings) don't count
            bool text = IsEditableText(el, cur);
            _onTextFocus(text);
        }
        catch { /* element vanished while we looked at it */ }
    }

    private static bool IsEditableText(System.Windows.Automation.AutomationElement el, System.Windows.Automation.AutomationElement.AutomationElementInformation cur)
    {
        if (cur.ControlType != System.Windows.Automation.ControlType.Edit) return false;
        if (!cur.IsEnabled) return false;
        if (el.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern, out var vp) &&
            vp is System.Windows.Automation.ValuePattern v && v.Current.IsReadOnly) return false;
        return true;
    }

    public void Dispose()
    {
        try { if (_handler != null) System.Windows.Automation.Automation.RemoveAutomationFocusChangedEventHandler(_handler); } catch { }
    }
}
