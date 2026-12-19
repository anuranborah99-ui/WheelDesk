using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace WheelDesk;

/// <summary>
/// A drawing of the MOZA R3 wheel, laid out like MOZA's official button diagram, with a callout for every
/// button that says what it does right now. Everything is drawn in a fixed 2800 x 1440 design space and
/// scaled to the control's size, so it stays sharp at any DPI or window size.
/// </summary>
public sealed class WheelDiagram : Control
{
    public const float DW = 2800, DH = 1440;
    private const float OX = 483; // shifts MOZA's diagram coordinates right to make room for the left callouts

    /// <summary>One callout: the button(s) it points at, its name, which side and the label row's centre.</summary>
    public sealed record Callout(string Key, string Name, float Bx, float By, bool Right, float Y);

    /// <summary>MOZA's numbering: 1 A, 2 B, 3 Y, 4 X, 5-8 D-pad, 13/14 paddles, 19-25 left side, 32-38 right side.</summary>
    public static readonly Callout[] Callouts =
    {
        new("B9.21", "FL", 780, 630, false, 125),
        new("B9.20", "WIP", 688, 580, false, 250),
        new("B9.19", "N", 625, 610, false, 373),
        new("B9.13", "Left paddle", 517, 565, false, 497),
        new("dpad", "D-pad", 657, 725, false, 710),
        new("B9.22", "CAM", 622, 858, false, 940),
        new("B9.23", "RADIO", 745, 937, false, 1064),
        new("B9.24", "S1", 885, 910, false, 1188),
        new("B9.25", "HOME", 920, 964, false, 1312),
        new("B9.34", "PL", 1062, 630, true, 125),
        new("B9.33", "BOX", 1155, 580, true, 250),
        new("B9.32", "P", 1218, 610, true, 373),
        new("B9.14", "Right paddle", 1325, 565, true, 497),
        new("abxy", "A  B  X  Y", 1183, 725, true, 710),
        new("B9.35", "R", 1220, 858, true, 940),
        new("B9.36", "START", 1097, 937, true, 1064),
        new("B9.37", "S2", 957, 910, true, 1188),
        new("B9.38", "MENU", 920, 1018, true, 1312),
    };

    /// <summary>Every physical control you can click on the picture: control id, centre and radius (design units).</summary>
    public static readonly (string id, float x, float y, float r)[] Hotspots =
    {
        ("B9.21", 780, 630, 30), ("B9.20", 688, 580, 30), ("B9.19", 625, 610, 30), ("B9.13", 512, 600, 60),
        ("H1.39.0.U", 657, 688, 26), ("H1.39.0.D", 657, 762, 26), ("H1.39.0.L", 620, 725, 26), ("H1.39.0.R", 694, 725, 26),
        ("B9.22", 622, 858, 30), ("B9.23", 745, 937, 55), ("B9.24", 885, 910, 28), ("B9.25", 920, 964, 32),
        ("B9.34", 1062, 630, 30), ("B9.33", 1155, 580, 30), ("B9.32", 1218, 610, 30), ("B9.14", 1332, 600, 60),
        ("B9.3", 1183, 680, 28), ("B9.4", 1136, 725, 28), ("B9.2", 1228, 725, 28), ("B9.1", 1183, 772, 28),
        ("B9.35", 1220, 858, 30), ("B9.36", 1097, 937, 55), ("B9.37", 957, 910, 28), ("B9.38", 920, 1018, 32),
    };

    /// <summary>The control drawn as selected (Buttons page), or null.</summary>
    public string? SelectedControl { get => _selected; set { _selected = value; Invalidate(); } }
    private string? _selected;
    /// <summary>Raised when a button or its callout is clicked (Buttons page). Off unless Clickable.</summary>
    public event Action<string>? ControlClicked;
    public bool Clickable { get; set; }
    private float _s = 1, _ox, _oy;
    private readonly List<(RectangleF box, string key)> _boxes = new();

    public static string CalloutOf(string control) => control switch
    {
        "B9.1" or "B9.2" or "B9.3" or "B9.4" => "abxy",
        "B9.5" or "B9.6" or "B9.7" or "B9.8" => "dpad",
        _ when control.StartsWith("H1.39.0.") => "dpad",
        _ => control
    };

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Clickable) Cursor = HitTest(e.Location) != null ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (Clickable && HitTest(e.Location) is { } id) ControlClicked?.Invoke(id);
        base.OnMouseClick(e);
    }

    private string? HitTest(Point p)
    {
        float x = (p.X - _ox) / _s, y = (p.Y - _oy) / _s;
        foreach (var h in Hotspots)
        {
            float dx = x - (h.x + OX), dy = y - h.y;
            if (dx * dx + dy * dy <= (h.r + 6) * (h.r + 6)) return h.id;
        }
        foreach (var (box, key) in _boxes)
            if (box.Contains(x, y)) return key switch { "abxy" => "B9.1", "dpad" => "H1.39.0.U", _ => key };
        return null;
    }

    /// <summary>Returns the lines of text for a callout key ("B9.n", "dpad" or "abxy").</summary>
    public Func<string, string[]> Describe { get; set; } = _ => Array.Empty<string>();

    public WheelDiagram()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg;
    }

    /// <summary>Sizes the control to a width, keeping the drawing's aspect ratio.</summary>
    public void FitWidth(int width) => Size = new Size(width, (int)Math.Round(width * DH / DW));

    private static PointF P(float x, float y) => new(x + OX, y);

    protected override void OnPaint(PaintEventArgs e) => M3.Safe(this, e, PaintCore);
    private void PaintCore(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float s = Math.Min(Width / DW, Height / DH);
        _s = s; _ox = (Width - DW * s) / 2; _oy = (Height - DH * s) / 2;
        g.TranslateTransform(_ox, _oy);
        g.ScaleTransform(s, s);
        DrawWheel(g);
        DrawCallouts(g);
        if (_selected != null)
        {
            using var ring = new Pen(Theme.Accent, 7);
            foreach (var h in Hotspots)
                if (h.id == _selected) g.DrawEllipse(ring, h.x + OX - h.r - 8, h.y - h.r - 8, 2 * (h.r + 8), 2 * (h.r + 8));
        }
    }

    // ---------- the wheel ----------
    private static GraphicsPath Rounded(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    private static RectangleF R(float x0, float y0, float x1, float y1) => new(x0 + OX, y0, x1 - x0, y1 - y0);
    private static GraphicsPath Poly(params float[] xy)
    {
        var pts = new PointF[xy.Length / 2];
        for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[i * 2], xy[i * 2 + 1]);
        var p = new GraphicsPath(); p.AddPolygon(pts); return p;
    }
    private static GraphicsPath Mirror(GraphicsPath src)
    {
        var p = (GraphicsPath)src.Clone();
        using var m = new Matrix(-1, 0, 0, 1, 2 * (922 + OX), 0);
        p.Transform(m); return p;
    }

    private static void DrawWheel(Graphics g)
    {
        var rimCol = Color.FromArgb(22, 23, 26);
        var rimHi = Color.FromArgb(40, 41, 45);

        // rim: round top, flatter D-shaped bottom
        using var top = new GraphicsPath(); top.AddEllipse(R(305, 110, 1539, 1290));
        using var rim = new Region(top);
        rim.Intersect(R(0, 0, 1900, 1150));
        using (var bottom = Rounded(R(470, 900, 1375, 1285), 220)) rim.Union(bottom);
        // holes
        using var holeEll = new GraphicsPath(); holeEll.AddEllipse(R(452, 210, 1392, 1190));
        using var upper = new Region(holeEll); upper.Intersect(R(0, 0, 1900, 548));
        using var lower = new Region(holeEll); lower.Intersect(R(0, 800, 1900, 1172));
        lower.Exclude(R(785, 780, 1060, 1200));
        rim.Exclude(upper); rim.Exclude(lower);
        using (var br = new LinearGradientBrush(R(300, 100, 1545, 1290), rimHi, rimCol, 90f)) g.FillRegion(br, rim);

        // top centre stripe
        var st = g.Save();
        g.SetClip(rim, CombineMode.Replace);
        using (var silver = new SolidBrush(Color.FromArgb(190, 192, 196))) g.FillRectangle(silver, R(890, 105, 952, 232));
        g.Restore(st);

        // paddles (behind the plate)
        using var paddle = Poly(518, 486, 570, 490, 576, 972, 500, 976, 455, 640, 468, 560);
        using var paddleR = Mirror(paddle);
        using (var pb = new SolidBrush(Color.FromArgb(60, 62, 68))) { g.FillPath(pb, paddle); g.FillPath(pb, paddleR); }

        // lower spoke and base
        using (var spoke = Poly(800, 800, 1045, 800, 1000, 1058, 845, 1058))
        using (var sb = new SolidBrush(Color.FromArgb(40, 41, 45))) g.FillPath(sb, spoke);
        using (var bas = Poly(850, 1056, 995, 1056, 1062, 1174, 783, 1174))
        using (var bb = new SolidBrush(Color.FromArgb(52, 53, 58))) g.FillPath(bb, bas);

        // plate
        var plate = Color.FromArgb(42, 44, 48);
        var plate2 = Color.FromArgb(28, 29, 32);
        using (var pod = Poly(585, 560, 760, 545, 792, 652, 598, 660))
        using (var podR = Mirror(pod))
        using (var podB = new SolidBrush(Color.FromArgb(52, 54, 58))) { g.FillPath(podB, pod); g.FillPath(podB, podR); }
        using (var main = Rounded(R(545, 640, 1300, 805), 34))
        using (var mb = new LinearGradientBrush(R(545, 640, 1300, 805), plate, plate2, 90f)) g.FillPath(mb, main);
        using (var hump = Poly(770, 650, 800, 545, 1045, 545, 1075, 650))
        using (var hb = new SolidBrush(plate)) g.FillPath(hb, hump);
        using (var low = Rounded(R(572, 790, 1272, 892), 40))
        using (var lb = new SolidBrush(Color.FromArgb(36, 37, 41))) g.FillPath(lb, low);

        // silver accent curves on the lower plate
        using (var silverPen = new Pen(Color.FromArgb(170, 172, 178), 7))
        {
            g.DrawBezier(silverPen, P(580, 806), P(740, 815), P(826, 860), P(838, 1000));
            g.DrawBezier(silverPen, P(1264, 806), P(1104, 815), P(1018, 860), P(1006, 1000));
        }

        // LED bar
        var led = R(815, 553, 1028, 572);
        using (var lg = new LinearGradientBrush(led, Color.Lime, Color.Red, 0f))
        {
            lg.InterpolationColors = new ColorBlend
            {
                Colors = new[] { Color.FromArgb(40, 220, 60), Color.FromArgb(150, 230, 40), Color.FromArgb(255, 200, 0), Color.FromArgb(240, 60, 40) },
                Positions = new[] { 0f, 0.4f, 0.7f, 1f }
            };
            using var lp = Rounded(led, 9); g.FillPath(lg, lp);
        }

        // screws
        using (var screw = new Pen(Color.FromArgb(68, 70, 76), 4))
            foreach (var (x, y) in new[] { (860f, 625f), (982f, 625f), (797f, 730f), (1045f, 730f), (860f, 838f), (982f, 838f) })
                g.DrawEllipse(screw, R(x - 20, y - 20, x + 20, y + 20));

        // MOZA hexagon
        using (var hex = Poly(865, 655, 975, 655, 1003, 705, 970, 805, 870, 805, 837, 705))
        using (var hexB = new SolidBrush(Color.FromArgb(18, 18, 20)))
        using (var hexP = new Pen(Color.FromArgb(70, 72, 78), 3)) { g.FillPath(hexB, hex); g.DrawPath(hexP, hex); }
        using (var mf = new Font("Segoe UI", 34, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var rf = new Font("Segoe UI", 12, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("MOZA", mf, Brushes.White, P(920, 716), c);
            using var dim = new SolidBrush(Color.FromArgb(170, 170, 176));
            g.DrawString("R  A  C  I  N  G", rf, dim, P(920, 744), c);
        }

        // ---- controls ----
        var btnFill = Color.FromArgb(24, 24, 26);
        var ring = Color.FromArgb(120, 122, 130);
        void Round(float x, float y, float r, string lab, Color? letter = null, float font = 18)
        {
            using var f = new SolidBrush(btnFill); using var p = new Pen(ring, 5);
            g.FillEllipse(f, R(x - r, y - r, x + r, y + r)); g.DrawEllipse(p, R(x - r, y - r, x + r, y + r));
            if (lab.Length == 0) return;
            using var tf = new Font("Segoe UI", letter != null ? 30 : font, FontStyle.Bold, GraphicsUnit.Pixel);
            using var tb = new SolidBrush(letter ?? Color.FromArgb(225, 225, 230));
            g.DrawString(lab, tf, tb, P(x, y + 1), new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        }
        void Rect(float x, float y, float w, float h, string lab)
        {
            using var f = new SolidBrush(btnFill); using var p = new Pen(ring, 4);
            using var path = Rounded(R(x - w / 2, y - h / 2, x + w / 2, y + h / 2), 6);
            g.FillPath(f, path); g.DrawPath(p, path);
            if (lab.Length == 0) return;
            using var tf = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel);
            g.DrawString(lab, tf, Brushes.Gainsboro, P(x, y + 1), new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        }
        void Knob(float x, float y, string lab)
        {
            using var o = new SolidBrush(Color.FromArgb(14, 14, 16)); using var op = new Pen(Color.FromArgb(90, 92, 98), 4);
            g.FillEllipse(o, R(x - 55, y - 55, x + 55, y + 55)); g.DrawEllipse(op, R(x - 55, y - 55, x + 55, y + 55));
            using var i = new LinearGradientBrush(R(x - 40, y - 40, x + 40, y + 40), Color.FromArgb(70, 72, 78), Color.FromArgb(20, 20, 22), 60f);
            g.FillEllipse(i, R(x - 40, y - 40, x + 40, y + 40));
            using var tf = new Font("Segoe UI", 17, FontStyle.Bold, GraphicsUnit.Pixel);
            g.DrawString(lab, tf, Brushes.White, P(x, y + 1), new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        }

        Round(688, 580, 24, "WIP", font: 14); Round(625, 610, 24, "N"); Round(780, 630, 22, "FL", font: 15);
        Round(1155, 580, 24, "BOX", font: 14); Round(1218, 610, 24, "P"); Round(1062, 630, 22, "PL", font: 15);
        Round(622, 858, 24, "CAM", font: 14); Round(1220, 858, 24, "R");
        Round(1183, 680, 24, "Y", Color.FromArgb(240, 200, 40)); Round(1136, 725, 24, "X", Color.FromArgb(60, 160, 255));
        Round(1228, 725, 24, "B", Color.FromArgb(240, 70, 70)); Round(1183, 772, 24, "A", Color.FromArgb(60, 200, 90));
        Knob(745, 937, "RADIO"); Knob(1097, 937, "START");
        Rect(885, 910, 48, 30, "S1"); Rect(957, 910, 48, 30, "S2");
        Rect(920, 964, 62, 30, "HOME"); Rect(920, 1018, 62, 30, "MENU");

        // D-pad (plus shape)
        using (var dp = new GraphicsPath())
        {
            float cx = 657, cy = 725, a = 62, w = 22;
            dp.AddPolygon(new[]
            {
                P(cx - w, cy - a), P(cx + w, cy - a), P(cx + w, cy - w), P(cx + a, cy - w), P(cx + a, cy + w), P(cx + w, cy + w),
                P(cx + w, cy + a), P(cx - w, cy + a), P(cx - w, cy + w), P(cx - a, cy + w), P(cx - a, cy - w), P(cx - w, cy - w)
            });
            using var fb = new SolidBrush(btnFill); using var pp = new Pen(ring, 5) { LineJoin = LineJoin.Round };
            g.FillPath(fb, dp); g.DrawPath(pp, dp);
        }
    }

    // ---------- callouts ----------
    private void DrawCallouts(Graphics g)
    {
        using var linePen = new Pen(Color.FromArgb(150, 165, 190), 4);
        using var dotFill = new SolidBrush(Theme.Accent);
        using var dotRing = new Pen(Color.White, 3);
        using var boxFill = new SolidBrush(Theme.Surface2);
        using var nameFont = new Font("Segoe UI", 36, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textFont = new Font("Segoe UI", 30, FontStyle.Regular, GraphicsUnit.Pixel);
        using var nameBrush = new SolidBrush(Theme.Accent);
        using var textBrush = new SolidBrush(Theme.Text);
        var fmt = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };

        const float boxW = 690, left0 = 20, right0 = DW - 20 - boxW;
        _boxes.Clear();
        string? selKey = _selected != null ? CalloutOf(_selected) : null;
        foreach (var c in Callouts)
        {
            var lines = Describe(c.Key);
            int n = Math.Max(1, lines.Length);
            float h = 28 + 44 + n * 38;
            float x0 = c.Right ? right0 : left0;
            var box = new RectangleF(x0, c.Y - h / 2, boxW, h);

            // line: horizontal from the box, then straight to the button (like MOZA's diagram)
            var btn = P(c.Bx, c.By);
            float edge = c.Right ? box.Left : box.Right;
            float bend = edge + (btn.X - edge) * 0.38f;
            g.DrawLines(linePen, new[] { new PointF(edge, c.Y), new PointF(bend, c.Y), btn });

            _boxes.Add((box, c.Key));
            using (var bp = Rounded(box, 18))
            {
                g.FillPath(boxFill, bp);
                if (c.Key == selKey) { using var sel = new Pen(Theme.Accent, 5); g.DrawPath(sel, bp); }
            }
            using (var accent = new SolidBrush(Theme.Accent))
                g.FillRectangle(accent, c.Right ? new RectangleF(box.Left, box.Top + 16, 6, h - 32) : new RectangleF(box.Right - 6, box.Top + 16, 6, h - 32));
            g.DrawString(c.Name, nameFont, nameBrush, new RectangleF(box.X + 24, box.Y + 12, boxW - 48, 46), fmt);
            for (int i = 0; i < lines.Length; i++)
                g.DrawString(lines[i], textFont, textBrush, new RectangleF(box.X + 24, box.Y + 58 + i * 38, boxW - 48, 38), fmt);

            g.FillEllipse(dotFill, btn.X - 10, btn.Y - 10, 20, 20);
            g.DrawEllipse(dotRing, btn.X - 10, btn.Y - 10, 20, 20);
        }
    }
}
