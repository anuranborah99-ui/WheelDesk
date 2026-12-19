using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace WheelDesk;

/// <summary>Small Material You (Material 3) building blocks drawn with GDI+: all DPI-aware.</summary>
public static class M3
{
    public static readonly string IconFont = FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    public static readonly Font Display = new("Segoe UI Variable Display", 20f, FontStyle.Bold);
    public static readonly Font TitleM = new("Segoe UI Variable Display", 12.5f, FontStyle.Bold);
    public static readonly Font Label = new("Segoe UI Variable Text", 10f, FontStyle.Bold);
    public static readonly Font Body = new("Segoe UI Variable Text", 10f);
    public static readonly Font Support = new("Segoe UI Variable Text", 9f);

    /// <summary>
    /// Runs a control's drawing code. If it fails, the error goes to the log (with the control's name) and the
    /// control is filled with its own colour, instead of WinForms' white box with a red cross.
    /// </summary>
    public static void Safe(Control c, PaintEventArgs e, Action<PaintEventArgs> draw)
    {
        try { draw(e); }
        catch (Exception ex)
        {
            Log.Throttled("paint:" + c.GetType().Name, "ERROR", $"Drawing {c.GetType().Name} '{c.Text}' failed: {ex}", 30000);
            try { e.Graphics.Clear(c.BackColor.A == 255 ? c.BackColor : Theme.Surface); } catch { }
        }
    }

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Max(1, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    public static void Hq(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }

    /// <summary>A page title and a one-line description.</summary>
    public static Control PageHeader(string title, string sub)
    {
        var p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 12), BackColor = Theme.Bg };
        p.Controls.Add(new System.Windows.Forms.Label { Text = title, AutoSize = true, Font = Display, ForeColor = Theme.Text, Margin = new Padding(0, 0, 0, 2) });
        p.Controls.Add(new System.Windows.Forms.Label { Text = sub, AutoSize = true, MaximumSize = new Size(760, 0), Font = Body, ForeColor = Theme.Faint, Margin = new Padding(2, 0, 0, 0) });
        return p;
    }

    /// <summary>Small section label inside a card.</summary>
    public static System.Windows.Forms.Label Section(string t) => new()
    {
        Text = t, AutoSize = true, Font = TitleM, ForeColor = Theme.Text, Margin = new Padding(0, 4, 0, 6)
    };

    public static System.Windows.Forms.Label Hint(string t, int maxWidth = 700) => new()
    {
        Text = t, AutoSize = true, MaximumSize = new Size(maxWidth, 0), Font = Support, ForeColor = Theme.Faint, Margin = new Padding(0, 2, 0, 8)
    };
}

/// <summary>Rounded "surface container" card. Children flow top to bottom.</summary>
public sealed class Card : FlowLayoutPanel
{
    public Card()
    {
        FlowDirection = FlowDirection.TopDown; WrapContents = false; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(22, 18, 22, 16); Margin = new Padding(0, 0, 0, 14);
        BackColor = Theme.Surface; // children inherit it; the corners are painted in the page colour
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    /// <summary>Width the card should take; children that stretch use the inner width.</summary>
    public int CardWidth { get; set; } = 760;

    public override Size GetPreferredSize(Size proposed)
    {
        var s = base.GetPreferredSize(proposed);
        return new Size(Math.Max(s.Width, Theme.Scale(this, CardWidth)), s.Height);
    }

    protected override void OnPaintBackground(PaintEventArgs e) => M3.Safe(this, e, PaintBgCore);
    private void PaintBgCore(PaintEventArgs e)
    {
        var g = e.Graphics; M3.Hq(g);
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        using var b = new SolidBrush(Theme.Surface);
        using var p = M3.Round(new RectangleF(0.5f, 0.5f, Width - 2, Height - 2), Theme.Scale(this, 20));
        g.FillPath(b, p);
        using var edge = new Pen(Color.FromArgb(22, 255, 255, 255), 1f); // hairline lift, like M3 surfaces on dark
        g.DrawPath(edge, p);
    }
}

/// <summary>Material 3 button: filled (primary), tonal, outlined or text. Pill shaped.</summary>
public class PillButton : Button
{
    public enum Kind { Filled, Tonal, Outlined, Text }
    public Kind Style { get; set; } = Kind.Tonal;
    public string Glyph { get; set; } = "";
    private bool _hover, _down;

    public PillButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand; Height = 40; Font = M3.Label; Margin = new Padding(0, 4, 10, 4);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

    public override Size GetPreferredSize(Size proposed)
    {
        using var g = CreateGraphics();
        var t = g.MeasureString(Text, Font);
        int icon = Glyph.Length > 0 ? Theme.Scale(this, 26) : 0;
        return new Size((int)t.Width + icon + Theme.Scale(this, 44), Theme.Scale(this, 40));
    }

    protected override void OnPaint(PaintEventArgs e) => M3.Safe(this, e, PaintCore);
    private void PaintCore(PaintEventArgs e)
    {
        var g = e.Graphics; M3.Hq(g);
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        if (Tag as string == "primary") Style = Kind.Filled;
        var (bg, fg) = Style switch
        {
            Kind.Filled => (Theme.Accent, Theme.OnAccent),
            Kind.Tonal => (Theme.Tonal, Theme.OnTonal),
            _ => (Color.Transparent, Theme.Accent)
        };
        if (!Enabled) { bg = bg.A == 0 ? bg : Color.FromArgb(40, Theme.Text); fg = Color.FromArgb(110, Theme.Text); }
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = M3.Round(r, Height / 2f);
        if (bg.A > 0) { using var b = new SolidBrush(bg); g.FillPath(b, path); }
        if (Style == Kind.Outlined) { using var pen = new Pen(Theme.Outline, 1f); g.DrawPath(pen, path); }
        // state layer
        int a = _down ? 30 : _hover ? 20 : 0;
        if (a > 0) { using var s = new SolidBrush(Color.FromArgb(a, fg)); g.FillPath(s, path); }
        if (Focused && ShowFocusCues) { using var fp = new Pen(Theme.Accent, 2f); g.DrawPath(fp, path); }

        using var tb = new SolidBrush(fg);
        var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        if (Glyph.Length > 0)
        {
            using var icf = new Font(M3.IconFont, Font.Size * 1.05f);
            var ts = g.MeasureString(Text, Font);
            float total = ts.Width + Theme.Scale(this, 26);
            float x0 = (Width - total) / 2;
            g.DrawString(Glyph, icf, tb, new RectangleF(x0, 0, Theme.Scale(this, 20), Height), fmt);
            g.DrawString(Text, Font, tb, new RectangleF(x0 + Theme.Scale(this, 26), 0, ts.Width + 4, Height), fmt);
        }
        else g.DrawString(Text, Font, tb, new RectangleF(0, 0, Width, Height), fmt);
    }
}

/// <summary>List row with a title, supporting text and a Material 3 switch on the right. Click anywhere to toggle.</summary>
public sealed class SwitchRow : Control
{
    private bool _checked, _hover;
    public string Hint { get; set; } = "";
    public event EventHandler? CheckedChanged;
    public int RowWidth { get; set; } = 716;

    public SwitchRow()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand; Font = M3.Body; Margin = new Padding(0, 2, 0, 2); TabStop = true;
    }

    public bool Checked
    {
        get => _checked;
        set { if (_checked == value) return; _checked = value; Invalidate(); CheckedChanged?.Invoke(this, EventArgs.Empty); }
    }

    protected override void OnCreateControl() { base.OnCreateControl(); Relayout(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Relayout(); }
    public void SetWidth(int w96) { RowWidth = w96; Relayout(); }
    private void Relayout()
    {
        if (Text.Length == 0 && Hint.Length == 0) return;
        int w = Theme.Scale(this, RowWidth);
        int textW = w - Theme.Scale(this, 80);
        using var g = CreateGraphics();
        float h = g.MeasureString(Text, M3.Body, textW).Height;
        if (Hint.Length > 0) h += g.MeasureString(Hint, M3.Support, textW).Height + Theme.Scale(this, 2);
        Size = new Size(w, Math.Max(Theme.Scale(this, 52), (int)h + Theme.Scale(this, 20)));
    }

    protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode is Keys.Space or Keys.Enter) Checked = !Checked; base.OnKeyDown(e); }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e) => M3.Safe(this, e, PaintCore);
    private void PaintCore(PaintEventArgs e)
    {
        var g = e.Graphics; M3.Hq(g);
        g.Clear(BackColor);
        float k = Theme.Factor(this);
        if (_hover) { using var hb = new SolidBrush(Color.FromArgb(10, Theme.Text)); using var hp = M3.Round(new RectangleF(0, 0, Width - 1, Height - 1), 12 * k); g.FillPath(hb, hp); }
        int textW = Width - (int)(80 * k);
        float x = 10 * k;
        using var tb = new SolidBrush(Theme.Text);
        using var sb = new SolidBrush(Theme.Faint);
        float th = g.MeasureString(Text, M3.Body, textW).Height;
        float hh = Hint.Length > 0 ? g.MeasureString(Hint, M3.Support, textW).Height : 0;
        float y = (Height - th - hh) / 2;
        g.DrawString(Text, M3.Body, tb, new RectangleF(x, y, textW, th + 2));
        if (Hint.Length > 0) g.DrawString(Hint, M3.Support, sb, new RectangleF(x, y + th, textW, hh + 2));

        // switch: 52 x 32 track, thumb 16 (off) / 24 (on)
        float tw = 52 * k, th2 = 32 * k;
        var track = new RectangleF(Width - tw - 10 * k, (Height - th2) / 2, tw, th2);
        using var tp = M3.Round(track, th2 / 2);
        if (_checked)
        {
            using var on = new SolidBrush(Theme.Accent); g.FillPath(on, tp);
            float d = 24 * k; var thumb = new RectangleF(track.Right - 4 * k - d, track.Y + (th2 - d) / 2, d, d);
            using var tbb = new SolidBrush(Theme.OnAccent); g.FillEllipse(tbb, thumb);
            using var ck = new Pen(Theme.Accent, 2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            float cx = thumb.X + d / 2, cy = thumb.Y + d / 2;
            g.DrawLines(ck, new[] { new PointF(cx - 5 * k, cy), new PointF(cx - 1.5f * k, cy + 3.5f * k), new PointF(cx + 5 * k, cy - 4 * k) });
        }
        else
        {
            using var off = new SolidBrush(Theme.Surface3); g.FillPath(off, tp);
            using var op = new Pen(Theme.Outline, 2f * k); g.DrawPath(op, tp);
            float d = 16 * k; var thumb = new RectangleF(track.X + 8 * k, track.Y + (th2 - d) / 2, d, d);
            using var tbb = new SolidBrush(Theme.Outline); g.FillEllipse(tbb, thumb);
        }
        if (Focused && ShowFocusCues) { using var fp = new Pen(Theme.Accent, 2f); using var r = M3.Round(new RectangleF(1, 1, Width - 3, Height - 3), 12 * k); g.DrawPath(fp, r); }
    }
}

/// <summary>Material 3 segmented button: one choice of a few, with a check on the selected segment.</summary>
public sealed class Segmented : Control
{
    private string[] _items = Array.Empty<string>();
    private int _sel = -1, _hover = -1;
    public event EventHandler? SelectedChanged;
    public int SegWidth { get; set; } = 180;

    public Segmented()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand; Font = M3.Label; Margin = new Padding(0, 4, 0, 8); TabStop = true;
    }

    public string[] Items { get => _items; set { _items = value; Relayout(); Invalidate(); } }
    public int SelectedIndex
    {
        get => _sel;
        set { if (_sel == value) return; _sel = value; Invalidate(); SelectedChanged?.Invoke(this, EventArgs.Empty); }
    }

    protected override void OnCreateControl() { base.OnCreateControl(); Relayout(); }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Relayout(); }
    private void Relayout() => Size = new Size(Theme.Scale(this, SegWidth) * Math.Max(1, _items.Length), Theme.Scale(this, 44));

    private int At(Point p) => _items.Length == 0 ? -1 : Math.Clamp(p.X * _items.Length / Math.Max(1, Width), 0, _items.Length - 1);
    protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != _hover) { _hover = h; Invalidate(); } base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseClick(MouseEventArgs e) { Focus(); SelectedIndex = At(e.Location); base.OnMouseClick(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left && _sel > 0) SelectedIndex = _sel - 1;
        if (e.KeyCode == Keys.Right && _sel < _items.Length - 1) SelectedIndex = _sel + 1;
        base.OnKeyDown(e);
    }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right || base.IsInputKey(k);

    protected override void OnPaint(PaintEventArgs e) => M3.Safe(this, e, PaintCore);
    private void PaintCore(PaintEventArgs e)
    {
        var g = e.Graphics; M3.Hq(g);
        g.Clear(BackColor);
        if (_items.Length == 0) return;
        float k = Theme.Factor(this);
        var outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var op = M3.Round(outer, outer.Height / 2);
        float seg = outer.Width / _items.Length;
        var st = g.Save();
        g.SetClip(op);
        for (int i = 0; i < _items.Length; i++)
        {
            var r = new RectangleF(outer.X + i * seg, outer.Y, seg, outer.Height);
            if (i == _sel) { using var b = new SolidBrush(Theme.Tonal); g.FillRectangle(b, r); }
            else if (i == _hover) { using var b = new SolidBrush(Color.FromArgb(14, Theme.Text)); g.FillRectangle(b, r); }
        }
        g.Restore(st);
        using var pen = new Pen(Theme.Outline, 1f);
        g.DrawPath(pen, op);
        for (int i = 1; i < _items.Length; i++) g.DrawLine(pen, outer.X + i * seg, outer.Y, outer.X + i * seg, outer.Bottom);

        var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        for (int i = 0; i < _items.Length; i++)
        {
            var r = new RectangleF(outer.X + i * seg, outer.Y, seg, outer.Height);
            using var tb = new SolidBrush(i == _sel ? Theme.OnTonal : Theme.Text);
            string t = (i == _sel ? "✓  " : "") + _items[i];
            g.DrawString(t, Font, tb, r, fmt);
        }
        if (Focused && ShowFocusCues) { using var fp = new Pen(Theme.Accent, 2f); g.DrawPath(fp, op); }
    }
}

/// <summary>Radio list: each option has a title and a description; the selected one is filled.</summary>
public sealed class ChoiceList : FlowLayoutPanel
{
    private readonly List<ChoiceItem> _rows = new();
    public event EventHandler? SelectedChanged;
    public int RowWidth { get; set; } = 716;

    public ChoiceList()
    {
        FlowDirection = FlowDirection.TopDown; WrapContents = false; AutoSize = true; Margin = new Padding(0, 2, 0, 8);
        BackColor = Theme.Surface;
    }

    public void SetItems(IEnumerable<(string title, string desc)> items)
    {
        Controls.Clear(); _rows.Clear();
        foreach (var (t, d) in items)
        {
            var row = new ChoiceItem { Text = t, Desc = d, RowWidth = RowWidth, BackColor = BackColor };
            int i = _rows.Count;
            row.Click += (_, _) => SelectedIndex = i;
            _rows.Add(row); Controls.Add(row);
        }
    }

    public void SetWidth(int w96) { RowWidth = w96; foreach (var r in _rows) r.SetWidth(w96); }

    private int _sel = -1;
    public int SelectedIndex
    {
        get => _sel;
        set
        {
            if (value == _sel) return;
            _sel = value;
            for (int i = 0; i < _rows.Count; i++) _rows[i].Selected = i == value;
            SelectedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class ChoiceItem : Control
    {
        private bool _sel, _hover;
        public string Desc { get; set; } = "";
        public int RowWidth { get; set; } = 716;
        public bool Selected { get => _sel; set { _sel = value; Invalidate(); } }

        public ChoiceItem()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; Margin = new Padding(0, 0, 0, 4);
        }
        protected override void OnCreateControl() { base.OnCreateControl(); Relayout(); }
        protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Relayout(); }
        public void SetWidth(int w96) { RowWidth = w96; Relayout(); }
        private void Relayout()
        {
            int w = Theme.Scale(this, RowWidth), tw = w - Theme.Scale(this, 64);
            using var g = CreateGraphics();
            float h = g.MeasureString(Text, M3.Label, tw).Height + (Desc.Length > 0 ? g.MeasureString(Desc, M3.Support, tw).Height : 0);
            Size = new Size(w, Math.Max(Theme.Scale(this, 52), (int)h + Theme.Scale(this, 20)));
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e) => M3.Safe(this, e, PaintCore);
        private void PaintCore(PaintEventArgs e)
        {
            var g = e.Graphics; M3.Hq(g);
            g.Clear(BackColor);
            float k = Theme.Factor(this);
            using var bg = M3.Round(new RectangleF(0, 0, Width - 1, Height - 1), 14 * k);
            if (_sel) { using var b = new SolidBrush(Theme.Tonal); g.FillPath(b, bg); }
            else if (_hover) { using var b = new SolidBrush(Color.FromArgb(12, Theme.Text)); g.FillPath(b, bg); }
            // radio
            float cx = 26 * k, cy = Height / 2f, r = 10 * k;
            using var rp = new Pen(_sel ? Theme.Accent : Theme.Outline, 2f * k);
            g.DrawEllipse(rp, cx - r, cy - r, 2 * r, 2 * r);
            if (_sel) { using var dot = new SolidBrush(Theme.Accent); g.FillEllipse(dot, cx - 5 * k, cy - 5 * k, 10 * k, 10 * k); }
            float x = 52 * k, tw = Width - 64 * k;
            float th = g.MeasureString(Text, M3.Label, (int)tw).Height;
            float dh = Desc.Length > 0 ? g.MeasureString(Desc, M3.Support, (int)tw).Height : 0;
            float y = (Height - th - dh) / 2;
            using var tb = new SolidBrush(_sel ? Theme.OnTonal : Theme.Text);
            using var db = new SolidBrush(_sel ? Color.FromArgb(200, Theme.OnTonal) : Theme.Faint);
            g.DrawString(Text, M3.Label, tb, new RectangleF(x, y, tw, th + 2));
            if (dh > 0) g.DrawString(Desc, M3.Support, db, new RectangleF(x, y + th, tw, dh + 2));
        }
    }
}

/// <summary>
/// Material 3 navigation rail: the app mark on top, then icon + label per destination. The pill indicator
/// slides to the selected destination.
/// </summary>
public sealed class NavRail : Control
{
    private readonly List<(string glyph, string label)> _items = new();
    private int _sel, _hover = -1;
    private float _ind = -1;                      // indicator position (item index, animated)
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    public event EventHandler? SelectedChanged;
    private static readonly Font LabelFont = new("Segoe UI Variable Text", 8.5f, FontStyle.Bold);
    private static readonly Font MarkFont = new("Segoe UI Variable Display", 9f, FontStyle.Bold);
    private static Font? _iconFont;
    private static Font IconFont => _iconFont ??= new Font(M3.IconFont, 14f);

    public NavRail()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Left; Width = 100; BackColor = Theme.Bg; Cursor = Cursors.Hand;
        _anim.Tick += (_, _) =>
        {
            float d = _sel - _ind;
            if (Math.Abs(d) < 0.02f) { _ind = _sel; _anim.Stop(); }
            else _ind += d * 0.28f;
            Invalidate();
        };
    }

    public void Add(string glyph, string label) { _items.Add((glyph, label)); Invalidate(); }
    public int SelectedIndex
    {
        get => _sel;
        set
        {
            if (value == _sel) return;
            _sel = value;
            if (_ind < 0) _ind = value; else _anim.Start();
            Invalidate();
            SelectedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private float ItemH => 68 * Theme.Factor(this);
    private float Top0 => 92 * Theme.Factor(this);
    private int At(Point p) { if (p.Y < Top0) return -1; int i = (int)((p.Y - Top0) / ItemH); return i >= 0 && i < _items.Count ? i : -1; }
    protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != _hover) { _hover = h; Invalidate(); } base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseClick(MouseEventArgs e) { int i = At(e.Location); if (i >= 0) SelectedIndex = i; base.OnMouseClick(e); }
    protected override void Dispose(bool disposing) { if (disposing) _anim.Dispose(); base.Dispose(disposing); }

    protected override void OnPaint(PaintEventArgs e) => M3.Safe(this, e, PaintCore);
    private void PaintCore(PaintEventArgs e)
    {
        var g = e.Graphics; M3.Hq(g);
        g.Clear(BackColor);
        float k = Theme.Factor(this);
        if (_ind < 0) _ind = _sel;
        var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        // app mark: a small steering wheel in an accent circle
        float mc = Width / 2f, my = 34 * k, mr = 20 * k;
        using (var mb = new SolidBrush(Theme.Accent)) g.FillEllipse(mb, mc - mr, my - mr, mr * 2, mr * 2);
        using (var wp = new Pen(Theme.OnAccent, 2.6f * k))
        {
            float wr = 10.5f * k;
            g.DrawEllipse(wp, mc - wr, my - wr, wr * 2, wr * 2);
            g.DrawLine(wp, mc - wr, my, mc + wr, my);
            g.DrawLine(wp, mc, my, mc, my + wr);
        }
        using (var tb = new SolidBrush(Theme.Muted)) g.DrawString("WheelDesk", MarkFont, tb, new RectangleF(0, my + mr + 2 * k, Width, 18 * k), c);

        // sliding indicator
        var ind = new RectangleF((Width - 56 * k) / 2, Top0 + _ind * ItemH + 6 * k, 56 * k, 32 * k);
        using (var ip = M3.Round(ind, 16 * k)) using (var ib = new SolidBrush(Theme.Tonal)) g.FillPath(ib, ip);

        for (int i = 0; i < _items.Count; i++)
        {
            float y = Top0 + i * ItemH;
            var pill = new RectangleF((Width - 56 * k) / 2, y + 6 * k, 56 * k, 32 * k);
            if (i == _hover && i != _sel)
            {
                using var pp = M3.Round(pill, 16 * k);
                using var b = new SolidBrush(Color.FromArgb(18, Theme.Text));
                g.FillPath(b, pp);
            }
            using var gb = new SolidBrush(i == _sel ? Theme.OnTonal : Theme.Faint);
            g.DrawString(_items[i].glyph, IconFont, gb, pill, c);
            using var lb = new SolidBrush(i == _sel ? Theme.Text : Theme.Faint);
            g.DrawString(_items[i].label, LabelFont, lb, new RectangleF(0, pill.Bottom + 3 * k, Width, 18 * k), c);
        }
        // hairline between the rail and the page
        using var hp = new Pen(Color.FromArgb(28, 255, 255, 255), 1f);
        g.DrawLine(hp, Width - 1, 12 * k, Width - 1, Height - 12 * k);
    }
}
