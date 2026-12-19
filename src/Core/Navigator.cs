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
    private BlockingCollection<Action> _q = new();
    private Thread _worker = null!;
    private long _busySince; // TickCount64 when the current job started, 0 = idle
    /// <summary>How long the current UI Automation job has been running (0 when idle).</summary>
    public long BusyMs { get { long b = Interlocked.Read(ref _busySince); return b == 0 ? 0 : Environment.TickCount64 - b; } }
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
        StartWorker();
    }

    private int _gen;
    private void StartWorker()
    {
        var q = _q;
        int gen = ++_gen;
        _worker = new Thread(() =>
        {
            foreach (var a in q.GetConsumingEnumerable())
            {
                Interlocked.Exchange(ref _busySince, Environment.TickCount64);
                try { a(); }
                catch (Exception ex) { Log.Throttled("nav", "WARN ", "Console navigation: " + ex.Message); }
                finally { if (gen == _gen) Interlocked.Exchange(ref _busySince, 0); }
            }
        })
        { IsBackground = true, Name = "WheelDesk navigator " + gen };
        _worker.SetApartmentState(ApartmentState.MTA);
        _worker.Start();
    }

    /// <summary>
    /// The app in front stopped answering UI Automation and the worker is stuck inside it. Abandon that
    /// worker (it ends by itself if the app ever answers) and start a fresh one so the D-pad works again.
    /// </summary>
    public void Reset(string why)
    {
        Log.Warn("Console navigation restarted: " + why);
        var old = _q;
        _q = new BlockingCollection<Action>();
        Interlocked.Exchange(ref _busySince, 0);
        _dirty = true;
        StartWorker();
        old.CompleteAdding();
        Hide();
    }

    public void Move(int dx, int dy)
    {
        // drop stale queued moves if the app is slow, so holding the D-pad never builds a backlog
        if (_q.Count > 2) return;
        Enqueue(() => DoMove(dx, dy));
    }

    public void Select() => Enqueue(DoSelect);
    private void Enqueue(Action a) { try { _q.Add(a); } catch (InvalidOperationException) { } }
    /// <summary>Show the highlight on the focused / nearest element without moving.</summary>
    public void Begin() => Enqueue(() => DoMove(0, 0));
    public void Invalidate() => Enqueue(() => _dirty = true);

    public void Hide()
    {
        if (!Active) return;
        Active = false;
        _ui.Post(_ => HighlightChanged?.Invoke(null), null);
    }

    /// <summary>Console mode on? In Mouse mode the navigator never moves the pointer or shows a highlight.</summary>
    public Func<bool> Allowed { get; set; } = () => true;

    private void Show(Rectangle r)
    {
        if (!Allowed()) { Hide(); return; }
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

        // the taskbar has focus (reached by pressing down at the bottom): use its own keyboard navigation,
        // which also keeps an auto-hidden taskbar on screen. Up leaves it again.
        if (IsTaskbar(fg))
        {
            Hide();
            if (still) return;
            if (dy < 0) { KeySender.Tap(new ushort[] { 0x1B }); _bottomHits = 0; }
            else KeySender.Tap(new[] { ArrowVk(dx, dy) });
            return;
        }

        // typing in a text box (and nothing highlighted yet): behave like normal arrow keys
        if (!still && !Active && FocusIsText())
        {
            KeySender.Tap(new[] { ArrowVk(dx, dy) });
            return;
        }

        bool newWindow = fg != _hwnd;
        // a rescan of a big page can take a moment: only wait for it when the cached list is known to be wrong
        // (another window, or the page scrolled / was clicked). A list that's merely old is used right away
        // and refreshed after this move.
        bool refreshAfter = false;
        if (newWindow || _dirty || _cands.Count == 0) Build(fg);
        else if ((DateTime.Now - _built).TotalSeconds > 5) refreshAfter = true;
        try { MoveWithin(fg, dx, dy, still, newWindow); }
        finally { if (refreshAfter && _q.Count == 0) Build(fg); }
    }

    /// <summary>Scans the window in front ahead of time (after an app switch or a scroll), so the next D-pad press is instant.</summary>
    public void Prefetch()
    {
        if (_q.Count > 0) return;
        Enqueue(() =>
        {
            IntPtr fg = Native.GetForegroundWindow();
            Native.GetWindowThreadProcessId(fg, out uint pid);
            if (fg == IntPtr.Zero || pid == _ownPid || IsTaskbar(fg) || !Allowed()) return;
            if (fg != _hwnd || _dirty) Build(fg);
        });
    }

    private void MoveWithin(IntPtr fg, int dx, int dy, bool still, bool newWindow)
    {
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
        if (next != null) { _bottomHits = 0; Show(next.Value); }
        else
        {
            Show(anchor);
            // pressing down again at the very bottom goes to the taskbar, even when it's hidden (Win+T shows and focuses it)
            if (dy <= 0) _bottomHits = 0;
            else if (++_bottomHits >= 2)
            {
                _bottomHits = 0;
                Hide();
                Log.Trace("console: down at the bottom -> taskbar");
                KeySender.Tap(new ushort[] { 0x5B, 0x54 });
            }
        }
    }

    private int _bottomHits;

    private static bool IsTaskbar(IntPtr hwnd)
    {
        string cls = Foreground.ClassOf(hwnd);
        return cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    private void DoSelect()
    {
        if (!Active)
        {
            // nothing highlighted (typing, or Tab navigation): A on a text box opens the keyboard, otherwise Enter
            if (FocusIsText()) _ui.Post(_ => Selected?.Invoke(), null);
            else KeySender.Tap(new ushort[] { 0x0D });
            return;
        }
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
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try { BuildCore(hwnd); }
        finally { Log.Debug($"console: scanned {Foreground.Info().exe} in {sw.ElapsedMilliseconds} ms, {_cands.Count} items"); }
    }

    private void BuildCore(IntPtr hwnd)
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

/// <summary>
/// Click-through selection highlight in the style of a console menu: a slim, soft white outline with a faint
/// blue glow and rounded corners. Drawn with per-pixel alpha (UpdateLayeredWindow) so the glow fades smoothly
/// into whatever is behind it, and it glides to the next item instead of jumping.
/// </summary>
public sealed class NavHighlight : Form
{
    private const int Glow = 10;
    private Rectangle _from, _to, _cur;
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    private readonly System.Diagnostics.Stopwatch _sw = new();
    private const double AnimMs = 110;

    public NavHighlight()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        _anim.Tick += (_, _) => Step();
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | 0x20 /*TRANSPARENT*/ | 0x80000 /*LAYERED*/;
            return cp;
        }
    }

    public void ShowAt(Rectangle? r)
    {
        if (r == null) { _anim.Stop(); Hide(); return; }
        var target = r.Value;
        if (!Visible || _cur.IsEmpty)
        {
            _cur = _from = _to = target;
            Render(target);
            Show();
            return;
        }
        _from = _cur; _to = target;
        _sw.Restart(); _anim.Start();
    }

    private void Step()
    {
        double t = Math.Min(1, _sw.Elapsed.TotalMilliseconds / AnimMs);
        double e = 1 - Math.Pow(1 - t, 3); // ease out
        int L(int a, int b) => (int)Math.Round(a + (b - a) * e);
        _cur = Rectangle.FromLTRB(L(_from.Left, _to.Left), L(_from.Top, _to.Top), L(_from.Right, _to.Right), L(_from.Bottom, _to.Bottom));
        Render(_cur);
        if (t >= 1) _anim.Stop();
    }

    private static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    private void Render(Rectangle item)
    {
        _cur = item;
        float k = Theme.FactorAt(new Point(item.X + item.Width / 2, item.Y + item.Height / 2));
        int glow = (int)Math.Round(Glow * k);
        var bounds = Rectangle.Inflate(item, glow + 3, glow + 3);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        using var bmp = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            var r = new RectangleF(glow + 3, glow + 3, item.Width, item.Height);
            float rad = Math.Min(10 * k, Math.Min(r.Width, r.Height) / 2);

            // soft glow: widening, fading strokes
            for (int i = glow; i >= 1; i--)
            {
                int a = (int)(42 * Math.Pow(1 - (double)i / (glow + 1), 2));
                using var gp = Round(RectangleF.Inflate(r, i, i), rad + i);
                using var pen = new Pen(Color.FromArgb(a, 120, 180, 255), 2f);
                g.DrawPath(pen, gp);
            }
            using (var body = Round(r, rad))
            {
                using var fill = new SolidBrush(Color.FromArgb(22, 255, 255, 255)); // a whisper of lift
                g.FillPath(fill, body);
                using var edge = new Pen(Color.FromArgb(235, 255, 255, 255), Math.Max(1.5f, 2f * k));
                g.DrawPath(edge, body);
            }
        }
        Bounds = bounds;
        Layered.Update(this, bmp, bounds.Location);
    }
}

/// <summary>Pushes a 32-bit premultiplied bitmap to a WS_EX_LAYERED window with per-pixel alpha.</summary>
internal static class Layered
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct SIZE { public int W, H; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT dst, ref SIZE size, IntPtr hdcSrc, ref POINT src, int key, ref BLENDFUNCTION blend, int flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);

    public static void Update(Form f, Bitmap bmp, Point at)
    {
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen);
        IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mem, hbmp);
        try
        {
            var size = new SIZE { W = bmp.Width, H = bmp.Height };
            var src = new POINT(); var dst = new POINT { X = at.X, Y = at.Y };
            var blend = new BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 255, Format = 1 /*AC_SRC_ALPHA*/ };
            UpdateLayeredWindow(f.Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2 /*ULW_ALPHA*/);
        }
        finally
        {
            SelectObject(mem, old); DeleteObject(hbmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
        }
    }
}
