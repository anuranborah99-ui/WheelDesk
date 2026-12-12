using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace WheelDesk;

/// <summary>
/// Console-style spatial navigation for any app: the D-pad jumps the highlight to the nearest button, link,
/// tab, list item, checkbox or text box in that direction (found through UI Automation), the pointer follows
/// the highlight, A clicks it and B goes back. If nothing is left in a direction the view scrolls.
/// Runs on its own MTA worker thread so slow apps never stall the controller loop.
/// </summary>
public sealed class Navigator : IDisposable
{
    private readonly BlockingCollection<Action> _q = new();
    private readonly Thread _worker;
    private readonly SynchronizationContext _ui;
    private readonly int _ownPid = Environment.ProcessId;

    private IntPtr _hwnd;
    private List<Rectangle> _cands = new();
    private DateTime _built = DateTime.MinValue;
    private volatile bool _dirty = true;
    public void MarkDirty() => _dirty = true;
    /// <summary>Raised on the UI thread after A clicked the highlighted item.</summary>
    public event Action? Selected;
    /// <summary>Raised (UI thread) when an app exposes no elements and Tab navigation is used instead; arg = exe name.</summary>
    public event Action<string>? FellBackToTab;
    private IntPtr _warnedHwnd;
    private bool _tabMode;
    private Rectangle _cur;

    /// <summary>A highlight is on screen (A/B act on it).</summary>
    public volatile bool Active;
    public event Action<Rectangle?>? HighlightChanged; // raised on the UI thread

    public Navigator(SynchronizationContext ui)
    {
        _ui = ui;
        _worker = new Thread(() => { foreach (var a in _q.GetConsumingEnumerable()) { try { a(); } catch { } } })
        { IsBackground = true, Name = "WheelDesk navigator" };
        _worker.SetApartmentState(ApartmentState.MTA);
        _worker.Start();
    }

    public void Move(int dx, int dy)
    {
        // drop stale queued moves if the app is slow, so holding the D-pad never builds a backlog
        if (_q.Count > 2) return;
        _q.Add(() => DoMove(dx, dy));
    }

    public void Select() => _q.Add(DoSelect);
    /// <summary>Show the highlight on the focused / nearest element without moving.</summary>
    public void Begin() => _q.Add(() => DoMove(0, 0));
    public void Invalidate() => _q.Add(() => _dirty = true);

    public void Hide()
    {
        if (!Active) return;
        Active = false;
        _ui.Post(_ => HighlightChanged?.Invoke(null), null);
    }

    private void Show(Rectangle r)
    {
        _cur = r;
        Active = true;
        Cursor.Position = new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
        _ui.Post(_ => HighlightChanged?.Invoke(r), null);
    }

    // ---------------- worker ----------------
    private void DoMove(int dx, int dy)
    {
        IntPtr fg = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(fg, out uint pid);
        if (fg == IntPtr.Zero || pid == _ownPid) return;

        bool still = dx == 0 && dy == 0;
        // typing in a text box (and nothing highlighted yet): behave like normal arrow keys
        if (!still && !Active && FocusIsText())
        {
            KeySender.Tap(new[] { ArrowVk(dx, dy) });
            return;
        }

        bool newWindow = fg != _hwnd;
        if (newWindow || _dirty || (DateTime.Now - _built).TotalSeconds > 5) Build(fg);

        // the app (or a browser page without accessibility turned on) exposes almost nothing:
        // fall back to Tab / Shift+Tab focus navigation, which every app and web page supports
        _tabMode = _cands.Count < 3;
        if (_tabMode)
        {
            Hide();
            if (!still) KeySender.Tap(dx > 0 || dy > 0 ? new ushort[] { 0x09 } : new ushort[] { 0x10, 0x09 });
            if (_warnedHwnd != fg)
            {
                _warnedHwnd = fg;
                string exe = Foreground.Info().exe;
                _ui.Post(_ => FellBackToTab?.Invoke(exe), null);
            }
            return;
        }

        if (!Active || newWindow || still)
        {
            // first press: start at the focused element, or the one nearest the pointer
            var start = FocusedRect() ?? Nearest(Cursor.Position);
            if (start != null) Show(start.Value);
            return;
        }

        // re-anchor to the closest real element (the page may have changed under us)
        var anchor = Nearest(Center(_cur)) ?? _cur;
        var next = Pick(anchor, dx, dy);
        if (next == null)
        {
            // nothing further that way: scroll the view and look again
            var c = Center(anchor);
            Cursor.Position = c;
            if (dy != 0) KeySender.Scroll(dy > 0 ? -240 : 240);
            else KeySender.Scroll(dx > 0 ? 240 : -240, horizontal: true);
            Thread.Sleep(180);
            Build(fg);
            next = Pick(anchor, dx, dy);
        }
        if (next != null) Show(next.Value);
        else Show(anchor);
    }

    private void DoSelect()
    {
        if (!Active) return;
        var c = Center(_cur);
        Cursor.Position = c;
        KeySender.MouseFlags(Native.MOUSEEVENTF_LEFTDOWN);
        KeySender.MouseFlags(Native.MOUSEEVENTF_LEFTUP);
        _dirty = true;
        _ui.Post(_ => Selected?.Invoke(), null);
    }

    private static ushort ArrowVk(int dx, int dy) => dx > 0 ? (ushort)0x27 : dx < 0 ? (ushort)0x25 : dy > 0 ? (ushort)0x28 : (ushort)0x26;
    private static Point Center(Rectangle r) => new(r.Left + r.Width / 2, r.Top + r.Height / 2);

    private static bool FocusIsText()
    {
        try
        {
            var f = AutomationElement.FocusedElement;
            return f != null && FocusWatcher.IsEditableText(f, f.Current);
        }
        catch { return false; }
    }

    private Rectangle? FocusedRect()
    {
        try
        {
            var f = AutomationElement.FocusedElement;
            if (f == null) return null;
            var r = ToRect(f.Current.BoundingRectangle);
            if (r.Width < 4 || r.Height < 4) return null;
            // only if it looks like one of our candidates (not the whole window)
            return _cands.Any(c => Math.Abs(c.X - r.X) < 6 && Math.Abs(c.Y - r.Y) < 6) ? r : null;
        }
        catch { return null; }
    }

    private Rectangle? Nearest(Point p)
    {
        Rectangle? best = null; double bd = double.MaxValue;
        foreach (var c in _cands)
        {
            var cc = Center(c);
            double d = Math.Pow(cc.X - p.X, 2) + Math.Pow(cc.Y - p.Y, 2);
            if (d < bd) { bd = d; best = c; }
        }
        return best;
    }

    /// <summary>Classic console/TV spatial navigation scoring.</summary>
    private Rectangle? Pick(Rectangle from, int dx, int dy)
    {
        var f = Center(from);
        Rectangle? best = null; double bestScore = double.MaxValue;
        foreach (var c in _cands)
        {
            if (c == from) continue;
            var cc = Center(c);
            double primary, ortho;
            bool overlap;
            if (dx != 0)
            {
                primary = dx > 0 ? cc.X - f.X : f.X - cc.X;
                if (primary <= 4) continue;
                overlap = c.Top < from.Bottom && c.Bottom > from.Top;          // same row
                ortho = overlap ? 0 : Math.Abs(cc.Y - f.Y);
            }
            else
            {
                primary = dy > 0 ? cc.Y - f.Y : f.Y - cc.Y;
                if (primary <= 4) continue;
                overlap = c.Left < from.Right && c.Right > from.Left;          // same column
                ortho = overlap ? 0 : Math.Abs(cc.X - f.X);
            }
            if (!overlap && ortho > primary * 3) continue;                    // way off to the side
            double score = primary + ortho * 2.5;
            if (score < bestScore) { bestScore = score; best = c; }
        }
        return best;
    }

    private static Rectangle ToRect(System.Windows.Rect r) =>
        r.IsEmpty || double.IsInfinity(r.Width) ? Rectangle.Empty : new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);

    private void Build(IntPtr hwnd)
    {
        _hwnd = hwnd; _dirty = false; _built = DateTime.Now;
        var list = new List<Rectangle>();
        try
        {
            var root = AutomationElement.FromHandle(hwnd);
            var win = ToRect(root.Current.BoundingRectangle);
            var screen = Screen.FromHandle(hwnd).Bounds;
            var view = Rectangle.Intersect(win, screen);
            double maxArea = view.Width * (double)view.Height * 0.45;

            var cond = new AndCondition(
                new PropertyCondition(AutomationElement.IsOffscreenProperty, false),
                new PropertyCondition(AutomationElement.IsEnabledProperty, true),
                new OrCondition(
                    new PropertyCondition(AutomationElement.IsKeyboardFocusableProperty, true),
                    new PropertyCondition(AutomationElement.IsInvokePatternAvailableProperty, true),
                    new PropertyCondition(AutomationElement.IsTogglePatternAvailableProperty, true),
                    new PropertyCondition(AutomationElement.IsSelectionItemPatternAvailableProperty, true),
                    new PropertyCondition(AutomationElement.IsExpandCollapsePatternAvailableProperty, true)));

            var cache = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            cache.Add(AutomationElement.BoundingRectangleProperty);
            cache.Add(AutomationElement.ControlTypeProperty);
            AutomationElementCollection found;
            using (cache.Activate()) found = root.FindAll(TreeScope.Descendants, cond);

            foreach (AutomationElement el in found)
            {
                var r = ToRect((System.Windows.Rect)el.GetCachedPropertyValue(AutomationElement.BoundingRectangleProperty));
                if (r.Width < 6 || r.Height < 6) continue;
                if (!view.IntersectsWith(r) || !view.Contains(Center(r))) continue;
                if (r.Width * (double)r.Height > maxArea) continue;              // big panes / documents
                var ct = el.GetCachedPropertyValue(AutomationElement.ControlTypeProperty) as ControlType;
                if (ct == ControlType.Window || ct == ControlType.Pane || ct == ControlType.Document || ct == ControlType.ScrollBar || ct == ControlType.Thumb) continue;
                // skip near-duplicates (a link and its inner text often share the same box)
                if (list.Any(o => Math.Abs(o.X - r.X) < 4 && Math.Abs(o.Y - r.Y) < 4 && Math.Abs(o.Width - r.Width) < 8 && Math.Abs(o.Height - r.Height) < 8)) continue;
                list.Add(r);
            }
        }
        catch { /* window closed or not accessible */ }
        _cands = list;
    }

    public void Dispose() { _q.CompleteAdding(); }
}

/// <summary>Click-through rounded highlight drawn around the element the D-pad selected.</summary>
public sealed class NavHighlight : Form
{
    private const int Pad = 6;
    public NavHighlight()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Magenta; TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | 0x20 | 0x80000;
            return cp;
        }
    }

    public void ShowAt(Rectangle? r)
    {
        if (r == null) { Hide(); return; }
        Bounds = Rectangle.Inflate(r.Value, Pad, Pad);
        if (!Visible) Show();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;
        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        using var outer = new Pen(Color.FromArgb(255, 200, 0), 4);
        using var inner = new Pen(Color.FromArgb(10, 132, 255), 2);
        g.DrawRectangle(outer, rect);
        g.DrawRectangle(inner, Rectangle.Inflate(rect, -3, -3));
    }
}
