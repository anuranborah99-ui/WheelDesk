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

    public static readonly bool SelfElevated = Environment.IsPrivilegedProcess;

    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr token, int cls, out int info, int len, out int ret);
    private static uint _elevPid;
    private static bool _elevPidResult;

    /// <summary>
    /// True when the app in front runs as administrator (and we don't): Windows then blocks the input we send.
    /// Checked by process, cached for the same process.
    /// </summary>
    public static bool ForegroundIsElevated()
    {
        if (SelfElevated) return false;
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid);
        if (pid == 0) return false;
        if (pid == _elevPid) return _elevPidResult;
        bool elevated = false;
        IntPtr h = OpenProcess(0x1000 /*PROCESS_QUERY_LIMITED_INFORMATION*/, false, pid);
        if (h != IntPtr.Zero)
        {
            try
            {
                if (OpenProcessToken(h, 0x0008 /*TOKEN_QUERY*/, out IntPtr tok))
                {
                    try { elevated = GetTokenInformation(tok, 20 /*TokenElevation*/, out int e, 4, out _) && e != 0; }
                    finally { Native.CloseHandle(tok); }
                }
                else elevated = Marshal.GetLastWin32Error() == 5; // access denied: a higher-integrity process
            }
            finally { Native.CloseHandle(h); }
        }
        _elevPid = pid; _elevPidResult = elevated;
        return elevated;
    }

    /// <summary>Exe of the foreground window, without the cache (safe from any thread).</summary>
    public static string ForegroundExe()
    {
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid);
        return pid != 0 ? ExeOf(pid) : "";
    }

    public static bool IsStartOrSearch(string exe) =>
        exe.Equals("StartMenuExperienceHost.exe", StringComparison.OrdinalIgnoreCase) ||
        exe.Equals("SearchHost.exe", StringComparison.OrdinalIgnoreCase) ||
        exe.Equals("SearchApp.exe", StringComparison.OrdinalIgnoreCase);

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
    private readonly Action<bool, string> _onTextFocus; // (a text box got focus?, exe of the focused app)
    private Thread? _thread;
    private System.Windows.Automation.AutomationFocusChangedEventHandler? _handler;
    private readonly int _ownPid = Environment.ProcessId;

    public FocusWatcher(Action<bool, string> onTextFocus) { _onTextFocus = onTextFocus; }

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
            _onTextFocus(text, text ? Foreground.ExeOf((uint)cur.ProcessId) : "");
        }
        catch { /* element vanished while we looked at it */ }
    }

    /// <summary>
    /// True for anything you can type into: plain text boxes, and also search boxes that web pages and apps
    /// mark as combo boxes (Google, YouTube, the Windows search box), and editable documents (contenteditable).
    /// </summary>
    public static bool IsEditableText(System.Windows.Automation.AutomationElement el, System.Windows.Automation.AutomationElement.AutomationElementInformation cur)
    {
        if (!cur.IsEnabled) return false;
        var ct = cur.ControlType;
        bool writable = el.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern, out var vp) &&
                        vp is System.Windows.Automation.ValuePattern v && !v.Current.IsReadOnly;
        bool readOnly = el.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern, out var vp2) &&
                        vp2 is System.Windows.Automation.ValuePattern v2 && v2.Current.IsReadOnly;
        if (ct == System.Windows.Automation.ControlType.Edit) return !readOnly;
        if (ct == System.Windows.Automation.ControlType.ComboBox) return writable;   // editable combo = search box
        if (ct == System.Windows.Automation.ControlType.Document) return writable;   // editable documents only, not web pages
        return false;
    }

    /// <summary>True when the element with keyboard focus (in another app) is something you can type into.</summary>
    public bool FocusedIsText()
    {
        try
        {
            var f = System.Windows.Automation.AutomationElement.FocusedElement;
            if (f == null) return false;
            var cur = f.Current;
            return cur.ProcessId != _ownPid && IsEditableText(f, cur);
        }
        catch { return false; }
    }

    /// <summary>
    /// Re-checks focus shortly after a click or a console-mode select. Clicking a text box that already had
    /// focus fires no focus event, so without this the keyboard wouldn't open.
    /// </summary>
    public void CheckSoon(Action onText)
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            Thread.Sleep(220);
            if (FocusedIsText()) onText();
        });
    }

    public void Dispose()
    {
        try { if (_handler != null) System.Windows.Automation.Automation.RemoveAutomationFocusChangedEventHandler(_handler); } catch { }
    }
}
