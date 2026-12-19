using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WheelDesk;

/// <summary>Dark, flat Windows 11 style for every WheelDesk window.</summary>
public static class Theme
{
    // Material You (Material 3) dark scheme from a blue seed colour
    public static readonly Color Bg = Color.FromArgb(17, 19, 24);          // surface
    public static readonly Color Surface = Color.FromArgb(29, 32, 36);     // surface container
    public static readonly Color Surface2 = Color.FromArgb(40, 42, 47);    // surface container high
    public static readonly Color Surface3 = Color.FromArgb(51, 53, 58);    // surface container highest
    public static readonly Color Hover = Color.FromArgb(55, 58, 66);
    public static readonly Color Border = Color.FromArgb(68, 71, 79);      // outline variant
    public static readonly Color Outline = Color.FromArgb(142, 144, 153);
    public static readonly Color Text = Color.FromArgb(226, 226, 233);     // on surface
    public static readonly Color Muted = Color.FromArgb(196, 198, 208);    // on surface variant
    public static readonly Color Faint = Color.FromArgb(150, 153, 163);
    public static readonly Color Accent = Color.FromArgb(173, 198, 255);   // primary
    public static readonly Color OnAccent = Color.FromArgb(0, 46, 105);    // on primary
    public static readonly Color AccentHover = Color.FromArgb(196, 214, 255);
    public static readonly Color Tonal = Color.FromArgb(62, 71, 89);       // secondary container
    public static readonly Color OnTonal = Color.FromArgb(218, 226, 249);
    public static readonly Color Warn = Color.FromArgb(255, 180, 171);     // error
    public static readonly Color Good = Color.FromArgb(120, 220, 150);

    public static readonly Font Body = new("Segoe UI Variable Text", 10f);
    public static readonly Font Small = new("Segoe UI Variable Text", 9f);
    public static readonly Font Title = new("Segoe UI Variable Display", 18f, FontStyle.Bold);
    public static readonly Font Section = new("Segoe UI Variable Display", 11f, FontStyle.Bold);

    // ---------- DPI / display-size handling ----------
    /// <summary>Call first in a form constructor: lay the form out in 96-DPI units, WinForms scales it to the monitor.</summary>
    public static void BeginForm(Form f)
    {
        f.SuspendLayout();
        f.AutoScaleDimensions = new SizeF(96F, 96F);
        f.AutoScaleMode = AutoScaleMode.Dpi;
    }

    /// <summary>Call last: applies the DPI scaling and makes sure the window fits the screen it opens on.</summary>
    public static void EndForm(Form f)
    {
        f.ResumeLayout(false);
        f.PerformLayout();
        f.Load += (_, _) => FitToScreen(f);
    }

    /// <summary>Shrinks a window (and its minimum size) to the working area of its screen and centres it.</summary>
    public static void FitToScreen(Form f)
    {
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        int maxW = (int)(wa.Width * 0.96), maxH = (int)(wa.Height * 0.94);
        f.MinimumSize = new Size(Math.Min(f.MinimumSize.Width, maxW), Math.Min(f.MinimumSize.Height, maxH));
        if (f.AutoSize) f.MaximumSize = new Size(maxW, maxH);
        else f.Size = new Size(Math.Min(f.Width, maxW), Math.Min(f.Height, maxH));
        f.Location = new Point(wa.Left + (wa.Width - f.Width) / 2, wa.Top + (wa.Height - f.Height) / 2);
    }

    /// <summary>Converts a 96-DPI pixel value to the control's current DPI (for custom painting).</summary>
    public static int Scale(Control c, int px) => (int)Math.Round(px * c.DeviceDpi / 96.0);
    public static float Factor(Control c) => c.DeviceDpi / 96f;

    /// <summary>DPI scale of the monitor under a point (for overlays sized before they have a window).</summary>
    public static float FactorAt(Point p)
    {
        try
        {
            var mon = MonitorFromPoint(p, 2);
            if (GetDpiForMonitor(mon, 0, out uint dx, out _) == 0) return dx / 96f;
        }
        catch { }
        return 1f;
    }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point pt, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr hmon, int type, out uint dpiX, out uint dpiY);

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    /// <summary>
    /// Dark scroll bars and edit/combo chrome. WinForms on .NET 8 draws these in the light theme even in a dark
    /// window, which shows up as bright bars and boxes.
    /// </summary>
    public static void DarkChrome(Control c)
    {
        void Apply()
        {
            try { SetWindowTheme(c.Handle, c is ComboBox ? "DarkMode_CFD" : "DarkMode_Explorer", null); } catch { }
        }
        if (c.IsHandleCreated) Apply(); else c.HandleCreated += (_, _) => Apply();
    }

    /// <summary>Dark title bar + rounded corners (Windows 11), dark caption colour.</summary>
    public static void DarkTitleBar(Form f)
    {
        void Apply()
        {
            try
            {
                int on = 1;
                DwmSetWindowAttribute(f.Handle, 20, ref on, 4);          // DWMWA_USE_IMMERSIVE_DARK_MODE
                int round = 2;
                DwmSetWindowAttribute(f.Handle, 33, ref round, 4);       // DWMWA_WINDOW_CORNER_PREFERENCE = round
                int cap = ColorTranslator.ToWin32(Bg);
                DwmSetWindowAttribute(f.Handle, 35, ref cap, 4);         // DWMWA_CAPTION_COLOR
            }
            catch { /* older Windows: ignore */ }
        }
        if (f.IsHandleCreated) Apply(); else f.HandleCreated += (_, _) => Apply();
    }

    /// <summary>Recursively styles a form and its controls.</summary>
    public static void Apply(Control root)
    {
        if (root is Form f)
        {
            f.BackColor = Bg; f.ForeColor = Text; f.Font = Body;
            DarkTitleBar(f);
        }
        foreach (Control c in root.Controls) Style(c);
    }

    private static void Style(Control c)
    {
        switch (c)
        {
            case Button b:
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                bool primary = b.Tag as string == "primary";
                b.BackColor = primary ? Accent : Tonal;
                b.FlatAppearance.MouseOverBackColor = primary ? AccentHover : Hover;
                b.FlatAppearance.MouseDownBackColor = primary ? Accent : Border;
                b.ForeColor = primary ? OnAccent : OnTonal;
                b.Cursor = Cursors.Hand;
                b.Height = Math.Max(b.Height, 34); // 96-DPI units, scaled with the form
                break;
            case CheckBox cb:
                cb.FlatStyle = FlatStyle.Flat;
                cb.FlatAppearance.CheckedBackColor = Accent;
                cb.FlatAppearance.BorderColor = Border;
                cb.ForeColor = Text;
                cb.Cursor = Cursors.Hand;
                break;
            case ComboBox co:
                co.FlatStyle = FlatStyle.Flat;
                co.BackColor = Surface2; co.ForeColor = Text;
                DarkChrome(co);
                break;
            case TextBox t:
                t.BackColor = Surface; t.ForeColor = Text; t.BorderStyle = BorderStyle.FixedSingle;
                DarkChrome(t);
                break;
            case ListBox l:
                l.BackColor = Surface; l.ForeColor = Text; l.BorderStyle = BorderStyle.None;
                break;
            case DataGridView g:
                StyleGrid(g);
                break;
            case SplitContainer sc:
                sc.BackColor = Border;
                sc.Panel1.BackColor = Bg; sc.Panel2.BackColor = Bg;
                break;
            case Label lb:
                if (lb.ForeColor == SystemColors.ControlText || lb.ForeColor == Color.Black) lb.ForeColor = Text;
                break;
        }
        if (c is Panel or FlowLayoutPanel or TableLayoutPanel && c.BackColor == SystemColors.Control) c.BackColor = Bg;
        if (c is ScrollableControl { AutoScroll: true } or ListBox) DarkChrome(c);
        foreach (Control child in c.Controls) Style(child);
    }

    public static void StyleGrid(DataGridView g)
    {
        g.BackgroundColor = Bg;
        g.BorderStyle = BorderStyle.None;
        g.GridColor = Border;
        g.EnableHeadersVisualStyles = false;
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.ColumnHeadersDefaultCellStyle.BackColor = Bg;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
        g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Bg;
        g.ColumnHeadersDefaultCellStyle.Font = Small;
        g.ColumnHeadersHeight = Scale(g, 34);
        g.DefaultCellStyle.BackColor = Surface;
        g.DefaultCellStyle.ForeColor = Text;
        g.DefaultCellStyle.SelectionBackColor = Tonal;
        g.DefaultCellStyle.SelectionForeColor = Text;
        g.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
        g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(30, 30, 36);
        g.RowTemplate.Height = Scale(g, 34);
        foreach (DataGridViewColumn col in g.Columns)
            if (col is DataGridViewButtonColumn bc) bc.FlatStyle = FlatStyle.Flat;
    }

    public static Label Heading(string text) => new()
    {
        Text = text.ToUpperInvariant(), AutoSize = true, Font = new Font("Segoe UI Variable Text", 8.5f, FontStyle.Bold),
        ForeColor = Muted, Margin = new Padding(0, 16, 0, 6)
    };

    /// <summary>Big title + subtitle header strip.</summary>
    public static Panel Header(string title, string subtitle)
    {
        var p = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Bg, Padding = new Padding(20, 12, 20, 8) };
        var sub = new Label { Text = subtitle, Dock = DockStyle.Top, AutoSize = false, Height = 22, ForeColor = Muted, Font = Body };
        var t = new Label { Text = title, Dock = DockStyle.Top, AutoSize = false, Height = 38, ForeColor = Text, Font = Title };
        p.Controls.Add(sub); p.Controls.Add(t);
        return p;
    }

    public static ToolStripRenderer MenuRenderer => new ToolStripProfessionalRenderer(new DarkMenuColors()) { RoundedEdges = true };

    private sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Surface;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Border;
    }
}

/// <summary>Flat slider with the label and value drawn inside the control. Drag, click, scroll or use arrow keys.</summary>
public sealed class SleekSlider : Control
{
    private int _min, _max = 100, _value;
    private bool _drag;
    public Func<int, string> Format { get; set; } = v => v.ToString();
    public event EventHandler? ValueChanged;

    public SleekSlider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        Height = 52; Width = 330; Cursor = Cursors.Hand; TabStop = true;
        BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Small;
    }

    public int Minimum { get => _min; set { _min = value; Value = _value; Invalidate(); } }
    public int Maximum { get => _max; set { _max = value; Value = _value; Invalidate(); } }
    public int Value
    {
        get => _value;
        set
        {
            int v = Math.Clamp(value, _min, Math.Max(_min, _max));
            if (v == _value) return;
            _value = v; Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private Rectangle Track
    {
        get
        {
            float k = DeviceDpi / 96f;
            return new((int)(10 * k), Height - (int)(18 * k), Width - (int)(20 * k), Math.Max(4, (int)(6 * k)));
        }
    }

    protected override void OnPaint(PaintEventArgs e) => M3.Safe(this, e, PaintCore);
    private void PaintCore(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        using var muted = new SolidBrush(Theme.Muted);
        using var txt = new SolidBrush(Theme.Text);
        float k = DeviceDpi / 96f;
        g.DrawString(Text, Font, muted, 6 * k, 4 * k);
        string val = Format(_value);
        var vs = g.MeasureString(val, Font);
        g.DrawString(val, Font, txt, Width - vs.Width - 6 * k, 4 * k);

        var t = Track;
        double frac = _max > _min ? (_value - _min) / (double)(_max - _min) : 0;
        int fx = t.X + (int)(frac * t.Width);
        using (var bg = new SolidBrush(Theme.Surface2)) FillRound(g, bg, t);
        using (var fg = new SolidBrush(Focused ? Theme.AccentHover : Theme.Accent)) FillRound(g, fg, new Rectangle(t.X, t.Y, Math.Max(t.Height, fx - t.X), t.Height));
        using var thumb = new SolidBrush(Color.White);
        int r = (int)(8 * k);
        g.FillEllipse(thumb, fx - r, t.Y + t.Height / 2 - r, r * 2, r * 2);
    }

    private static void FillRound(Graphics g, Brush b, Rectangle r)
    {
        using var p = new GraphicsPath();
        int d = r.Height;
        p.AddArc(r.X, r.Y, d, d, 90, 180);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
        p.CloseFigure();
        g.FillPath(b, p);
    }

    private void SetFromX(int x)
    {
        var t = Track;
        double frac = Math.Clamp((x - t.X) / (double)t.Width, 0, 1);
        Value = _min + (int)Math.Round(frac * (_max - _min));
    }

    protected override void OnMouseDown(MouseEventArgs e) { Focus(); _drag = true; SetFromX(e.X); }
    protected override void OnMouseMove(MouseEventArgs e) { if (_drag) SetFromX(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) { _drag = false; }
    protected override void OnMouseWheel(MouseEventArgs e) { Value += Math.Sign(e.Delta); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Left or Keys.Down) Value--;
        if (e.KeyCode is Keys.Right or Keys.Up) Value++;
    }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
}

/// <summary>Click-through overlay that pulses rings around a screen point (used by "find pointer").</summary>
public sealed class PointerFlash : Form
{
    private readonly System.Windows.Forms.Timer _t = new() { Interval = 16 };
    private DateTime _start;
    private int Size_ = 260;
    private const double Duration = 1.1;

    public PointerFlash()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Magenta; TransparencyKey = Color.Magenta;
        Size = new Size(Size_, Size_);
        DoubleBuffered = true;
        _t.Tick += (_, _) =>
        {
            if ((DateTime.Now - _start).TotalSeconds > Duration) { _t.Stop(); Hide(); }
            else Invalidate();
        };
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

    public void FlashAt(Point p)
    {
        Size_ = (int)(260 * Theme.FactorAt(p));
        Size = new Size(Size_, Size_);
        Location = new Point(p.X - Size_ / 2, p.Y - Size_ / 2);
        _start = DateTime.Now;
        if (!Visible) Show();
        _t.Start();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) => M3.Safe(this, e, PaintCore);
    private void PaintCore(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None; // keep edges crisp against the transparency key
        double t = (DateTime.Now - _start).TotalSeconds;
        int c = Size_ / 2;
        for (int i = 0; i < 3; i++)
        {
            double k = (t - i * 0.22) / 0.6;
            if (k < 0 || k > 1) continue;
            int r = (int)(14 + k * (Size_ / 2 - 18));
            using var pen = new Pen(i % 2 == 0 ? Theme.Accent : Color.FromArgb(255, 200, 0), (float)((7 * (1 - k) + 2) * Size_ / 260.0));
            g.DrawEllipse(pen, c - r, c - r, r * 2, r * 2);
        }
        bool on = ((int)(t * 8)) % 2 == 0;
        if (on)
        {
            using var dot = new SolidBrush(Color.FromArgb(255, 200, 0));
            g.FillEllipse(dot, c - 9, c - 9, 18, 18);
        }
    }
}

/// <summary>Big rounded badge in the middle of the screen, e.g. "Console mode".</summary>
public sealed class Toast : Form
{
    private readonly System.Windows.Forms.Timer _t = new() { Interval = 1400 };
    private string _title = "", _sub = "";
    private float _k = 1;

    public Toast()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Magenta; TransparencyKey = Color.Magenta;
        DoubleBuffered = true;
        Size = new Size(520, 130);
        _t.Tick += (_, _) => { _t.Stop(); Hide(); };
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

    public void Pop(string title, string sub, int ms = 1400)
    {
        _title = title; _sub = sub;
        _k = Theme.FactorAt(Cursor.Position);
        Size = new Size((int)(560 * _k), (int)(130 * _k));
        var scr = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(scr.Left + (scr.Width - Width) / 2, scr.Top + (int)(scr.Height * 0.18));
        _t.Stop(); _t.Interval = ms; _t.Start();
        if (!Visible) Show();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) => M3.Safe(this, e, PaintCore);
    private void PaintCore(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;
        using (var b = new SolidBrush(Color.FromArgb(28, 28, 34))) g.FillRectangle(b, 0, 0, Width, Height);
        using (var p = new Pen(Theme.Accent, 3)) g.DrawRectangle(p, 1, 1, Width - 3, Height - 3);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var f1 = new Font("Segoe UI Variable Display", 24f, FontStyle.Bold);
        using var f2 = new Font("Segoe UI Variable Text", 11f);
        using var sf = new StringFormat { Alignment = StringAlignment.Center };
        using var t1 = new SolidBrush(Theme.Text);
        using var t2 = new SolidBrush(Theme.Muted);
        g.DrawString(_title, f1, t1, new RectangleF(0, 18 * _k, Width, 50 * _k), sf);
        g.DrawString(_sub, f2, t2, new RectangleF(10 * _k, 74 * _k, Width - 20 * _k, 50 * _k), sf);
    }
}

public sealed class DoubleBufferedPanel : Panel
{
    public DoubleBufferedPanel() { DoubleBuffered = true; ResizeRedraw = true; }
}
