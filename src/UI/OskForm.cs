using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace WheelDesk;

/// <summary>
/// On-screen keyboard that never steals focus (WS_EX_NOACTIVATE), so text goes to the app you were in.
/// Use it with the pointer (click keys) or with the D-pad + "type highlighted key" button.
/// </summary>
public sealed class OskForm : Form
{
    private enum K { Char, Vk, Shift, Ctrl, Alt, Win, Caps, Hide, Move }

    private sealed class Key
    {
        public string Label = "";
        public char Normal, Shifted;
        public ushort Vk;
        public K Kind;
        public float W = 1;
        public RectangleF Rect;
    }

    private readonly List<List<Key>> _rows = new();
    private int _hr = 2, _hc = 5; // highlighted row / col
    private bool _shift, _ctrl, _alt, _win, _caps, _top;
    private Key? _pressedKey;
    private Point _dragStart;
    private bool _dragging;
    private int Strip => (int)(18 * DeviceDpi / 96f);
    private static readonly Font StripFont = new("Segoe UI", 8f);

    public OskForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(32, 32, 36);
        Opacity = 0.96;
        Text = "WheelDesk keyboard";
        Build();
        PlaceOnScreen();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
        base.WndProc(ref m);
    }

    private void Row(params Key[] keys) => _rows.Add(keys.ToList());
    private static Key C(char n, char s) => new() { Label = n.ToString(), Normal = n, Shifted = s, Kind = K.Char };
    private static Key V(string label, Keys vk, float w = 1) => new() { Label = label, Vk = (ushort)vk, Kind = K.Vk, W = w };
    private static Key M(string label, K kind, float w = 1) => new() { Label = label, Kind = kind, W = w };

    private void Build()
    {
        Row(V("Esc", Keys.Escape), C('`', '~'), C('1', '!'), C('2', '@'), C('3', '#'), C('4', '$'), C('5', '%'), C('6', '^'),
            C('7', '&'), C('8', '*'), C('9', '('), C('0', ')'), C('-', '_'), C('=', '+'), V("⌫", Keys.Back, 2));
        Row(V("Tab", Keys.Tab, 1.5f), C('q', 'Q'), C('w', 'W'), C('e', 'E'), C('r', 'R'), C('t', 'T'), C('y', 'Y'), C('u', 'U'),
            C('i', 'I'), C('o', 'O'), C('p', 'P'), C('[', '{'), C(']', '}'), C('\\', '|'), V("Del", Keys.Delete, 1.5f));
        Row(M("Caps", K.Caps, 1.75f), C('a', 'A'), C('s', 'S'), C('d', 'D'), C('f', 'F'), C('g', 'G'), C('h', 'H'), C('j', 'J'),
            C('k', 'K'), C('l', 'L'), C(';', ':'), C('\'', '"'), V("Enter ⏎", Keys.Enter, 2.25f));
        Row(M("Shift", K.Shift, 2.25f), C('z', 'Z'), C('x', 'X'), C('c', 'C'), C('v', 'V'), C('b', 'B'), C('n', 'N'), C('m', 'M'),
            C(',', '<'), C('.', '>'), C('/', '?'), V("↑", Keys.Up), V("Home", Keys.Home), V("End", Keys.End));
        var space = C(' ', ' '); space.Label = "Space"; space.W = 5.5f;
        Row(M("Ctrl", K.Ctrl, 1.25f), M("Win", K.Win, 1.25f), M("Alt", K.Alt, 1.25f), space,
            V("←", Keys.Left), V("↓", Keys.Down), V("→", Keys.Right), M("⇅", K.Move), M("Hide", K.Hide, 1.5f));
    }

    /// <summary>Opens away from the pointer (the pointer is usually on the text box you're typing in).</summary>
    public void PlaceOnScreen()
    {
        var scr = Screen.FromPoint(Cursor.Position).WorkingArea;
        _top = Cursor.Position.Y > scr.Top + scr.Height * 0.55;
        Place(scr);
    }

    private void Place(Rectangle scr)
    {
        // scale with the monitor's DPI; on small or portrait screens use nearly the full width
        float k = Theme.FactorAt(new Point(scr.Left + scr.Width / 2, scr.Top + scr.Height / 2));
        double share = scr.Width < 1300 * k ? 0.96 : 0.62;
        int w = (int)Math.Min(1200 * k, scr.Width * share);
        int h = Math.Min((int)(w * 0.34) + Strip, (int)(scr.Height * 0.45));
        Size = new Size(w, h);
        Location = new Point(scr.Left + (scr.Width - w) / 2, _top ? scr.Top + 8 : scr.Bottom - h - 8);
        Layout_();
        Invalidate();
    }

    private void Layout_()
    {
        float pad = 6;
        float rowH = (ClientSize.Height - Strip - pad) / (float)_rows.Count;
        float maxUnits = _rows.Max(r => r.Sum(k => k.W));
        float unit = (ClientSize.Width - pad) / maxUnits;
        for (int r = 0; r < _rows.Count; r++)
        {
            float x = pad / 2;
            float units = _rows[r].Sum(k => k.W);
            float stretch = maxUnits / units; // make every row full width
            foreach (var k in _rows[r])
            {
                float w = k.W * unit * stretch;
                k.Rect = new RectangleF(x + 2, Strip + pad / 2 + r * rowH + 2, w - 4, rowH - 4);
                x += w;
            }
        }
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); if (_rows.Count > 0) Layout_(); }

    protected override void OnPaint(PaintEventArgs e) => M3.Safe(this, e, PaintCore);
    private void PaintCore(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var sf0 = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (var stripBrush = new SolidBrush(Color.FromArgb(150, 150, 160)))
            g.DrawString("D-pad move  ·  R type key  ·  X ⌫  ·  Y space  ·  A Enter + close  ·  B close  ·  drag here to move", StripFont, stripBrush,
                new RectangleF(0, 0, ClientSize.Width, Strip), sf0);

        float fontSize = Math.Max(9, _rows[0][1].Rect.Height * 0.32f);
        using var font = new Font("Segoe UI", fontSize, FontStyle.Regular, GraphicsUnit.Pixel);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        bool upper = _shift ^ _caps;
        for (int r = 0; r < _rows.Count; r++)
            for (int c = 0; c < _rows[r].Count; c++)
            {
                var k = _rows[r][c];
                bool active = (k.Kind == K.Shift && _shift) || (k.Kind == K.Ctrl && _ctrl) || (k.Kind == K.Alt && _alt) ||
                              (k.Kind == K.Win && _win) || (k.Kind == K.Caps && _caps);
                bool hl = r == _hr && c == _hc;
                Color fill = k == _pressedKey ? Color.FromArgb(0, 120, 215)
                    : active ? Color.FromArgb(0, 90, 160)
                    : k.Kind == K.Char ? Color.FromArgb(58, 58, 64) : Color.FromArgb(46, 46, 52);
                using var path = Rounded(k.Rect, 6);
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (hl) using (var p = new Pen(Color.FromArgb(255, 200, 0), 3)) g.DrawPath(p, path);
                string label = k.Label;
                if (k.Kind == K.Char && k.Label.Length == 1)
                    label = ((char.IsLetter(k.Normal) ? upper : _shift) ? k.Shifted : k.Normal).ToString();
                g.DrawString(label, font, Brushes.White, k.Rect, sf);
            }
    }

    private static GraphicsPath Rounded(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private Key? HitTest(Point p)
    {
        for (int r = 0; r < _rows.Count; r++)
            for (int c = 0; c < _rows[r].Count; c++)
                if (_rows[r][c].Rect.Contains(p)) { return _rows[r][c]; }
        return null;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (e.Y < Strip) { _dragging = true; _dragStart = e.Location; return; }
        var k = HitTest(e.Location);
        if (k == null) return;
        for (int r = 0; r < _rows.Count; r++) { int c = _rows[r].IndexOf(k); if (c >= 0) { _hr = r; _hc = c; } }
        Press(k);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging) Location = new Point(Location.X + e.X - _dragStart.X, Location.Y + e.Y - _dragStart.Y);
    }

    protected override void OnMouseUp(MouseEventArgs e) { _dragging = false; }

    // ----- controller navigation -----
    public void Navigate(int dx, int dy)
    {
        if (dy != 0)
        {
            var cur = _rows[_hr][_hc].Rect;
            float cx = cur.X + cur.Width / 2;
            _hr = (_hr + dy + _rows.Count) % _rows.Count;
            var row = _rows[_hr];
            _hc = Enumerable.Range(0, row.Count).OrderBy(i => Math.Abs(row[i].Rect.X + row[i].Rect.Width / 2 - cx)).First();
        }
        if (dx != 0) _hc = (_hc + dx + _rows[_hr].Count) % _rows[_hr].Count;
        Invalidate();
    }

    public void PressHighlighted() => Press(_rows[_hr][_hc]);

    private async void Press(Key k)
    {
        _pressedKey = k; Invalidate();
        switch (k.Kind)
        {
            case K.Shift: _shift = !_shift; break;
            case K.Ctrl: _ctrl = !_ctrl; break;
            case K.Alt: _alt = !_alt; break;
            case K.Win: _win = !_win; break;
            case K.Caps: _caps = !_caps; break;
            case K.Hide: Hide(); break;
            case K.Move: _top = !_top; Place(Screen.FromControl(this).WorkingArea); break;
            case K.Vk: SendWithMods(new List<ushort> { k.Vk }); ClearOneShot(); break;
            case K.Char:
                if (_ctrl || _alt || _win)
                {
                    short scan = VkKeyScan(k.Normal);
                    if (scan != -1) SendWithMods(new List<ushort> { (ushort)(scan & 0xFF) });
                }
                else
                {
                    bool up = char.IsLetter(k.Normal) ? _shift ^ _caps : _shift;
                    KeySender.TypeChar(up ? k.Shifted : k.Normal);
                }
                ClearOneShot();
                break;
        }
        await System.Threading.Tasks.Task.Delay(110);
        _pressedKey = null; Invalidate();
    }

    private void SendWithMods(List<ushort> keys)
    {
        var all = new List<ushort>();
        if (_ctrl) all.Add((ushort)Keys.ControlKey);
        if (_alt) all.Add((ushort)Keys.Menu);
        if (_win) all.Add((ushort)Keys.LWin);
        if (_shift) all.Add((ushort)Keys.ShiftKey);
        all.AddRange(keys);
        KeySender.Tap(all);
    }

    private void ClearOneShot() { _shift = _ctrl = _alt = _win = false; Invalidate(); }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short VkKeyScan(char ch);
}
