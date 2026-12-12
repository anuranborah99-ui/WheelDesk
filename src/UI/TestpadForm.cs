using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace WheelDesk;

/// <summary>
/// Tuning testpad: live meters, every tuning slider (applied instantly), a target test that measures
/// overshoot separately for side-to-side, moving down and moving up, and one-click suggestions.
/// </summary>
public sealed class TestpadForm : Form
{
    private readonly Engine _engine;
    private readonly Func<Settings> _settings;
    private readonly DoubleBufferedPanel _canvas = new();
    private readonly DoubleBufferedPanel _meters = new();
    private readonly Label _stats = new();
    private readonly Button _startBtn = new(), _applyBtn = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private readonly Random _rng = new();
    private bool _loading;

    private readonly ComboBox _mode = new(), _layout = new(), _clicks = new();
    private SleekSlider _sens = null!, _accel = null!, _gSpeed = null!, _gCurve = null!, _gDead = null!,
        _bSpeed = null!, _bCurve = null!, _bDead = null!, _scroll = null!, _dspeed = null!, _dramp = null!,
        _dstart = null!, _rdelay = null!, _rrate = null!;
    private SleekSlider[] _all = Array.Empty<SleekSlider>();
    private readonly CheckBox _swap = new(), _both = new();

    // test state
    private const int Trials = 15;
    private static readonly int[] Radii = { 34, 24, 16 };
    private bool _testing;
    private int _trial;
    private PointF _target; private int _radius;
    private bool _targetBelow;
    private DateTime _trialStart;
    private Point _last; private bool _hasLast;
    private double _path, _straight;
    private int _xDir, _yDir; private double _xRun, _yRun; private int _xRev, _yRev;
    private int _misses;
    private readonly List<TrialResult> _results = new();
    private readonly List<Point> _trail = new();
    private Settings? _suggestion;
    private string _suggestionText = "";

    private sealed record TrialResult(double Seconds, double PathRatio, int XRev, int YRev, bool Below);

    public TestpadForm(Engine engine, Func<Settings> settings)
    {
        Theme.BeginForm(this);
        _engine = engine; _settings = settings;
        Text = "WheelDesk – tuning testpad";
        Icon = TrayApp.MakeIcon();
        Size = new Size(1320, 900);
        MinimumSize = new Size(1040, 700);
        StartPosition = FormStartPosition.CenterScreen;

        var right = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 390, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(16, 0, 16, 16), BackColor = Theme.Bg };
        var canvasHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20, 0, 8, 16), BackColor = Theme.Bg };
        canvasHost.Controls.Add(_canvas);
        Controls.Add(canvasHost);
        Controls.Add(right);
        Controls.Add(Theme.Header("Tuning testpad", "Drive the pointer around, run the target test, and let WheelDesk suggest settings. Changes apply instantly."));
        _canvas.Dock = DockStyle.Fill;
        _canvas.BackColor = Color.FromArgb(18, 18, 22);
        _canvas.Paint += PaintCanvas;
        _canvas.MouseDown += CanvasMouseDown;

        _meters.Size = new Size(340, 156);
        _meters.BackColor = Theme.Bg;
        _meters.Paint += PaintMeters;
        right.Controls.Add(Theme.Heading("Live input"));
        right.Controls.Add(_meters);

        right.Controls.Add(Theme.Heading("What moves the pointer"));
        _layout.DropDownStyle = ComboBoxStyle.DropDownList; _layout.Width = 340;
        foreach (var l in Settings.PointerLayouts) _layout.Items.Add(l.label);
        right.Controls.Add(_layout);

        right.Controls.Add(Theme.Heading("Which buttons click"));
        _clicks.DropDownStyle = ComboBoxStyle.DropDownList; _clicks.Width = 340;
        foreach (var l in Settings.ClickLayouts) _clicks.Items.Add(l.label);
        right.Controls.Add(_clicks);

        right.Controls.Add(Theme.Heading("Steering"));
        _mode.DropDownStyle = ComboBoxStyle.DropDownList; _mode.Width = 340;
        _mode.Items.AddRange(new object[] { "Knob: turning moves the pointer", "Joystick: angle sets speed (needs centre spring)" });
        right.Controls.Add(_mode);
        _sens = Slider(right, "Sensitivity", 1, 40, v => (v / 4.0).ToString("0.00"));
        _accel = Slider(right, "Acceleration (fast turns go further)", 0, 30, v => (v / 10.0).ToString("0.0"));

        right.Controls.Add(Theme.Heading("Gas pedal"));
        _gSpeed = Slider(right, "Top speed", 3, 60, v => $"{v * 100} px/s");
        _gCurve = Slider(right, "Curve (higher = finer near rest)", 10, 40, v => (v / 10.0).ToString("0.0"));
        _gDead = Slider(right, "Dead zone", 0, 25, v => v + " %");

        right.Controls.Add(Theme.Heading("Brake pedal"));
        _bSpeed = Slider(right, "Top speed", 3, 60, v => $"{v * 100} px/s");
        _bCurve = Slider(right, "Curve (higher = finer near rest)", 10, 40, v => (v / 10.0).ToString("0.0"));
        _bDead = Slider(right, "Dead zone", 0, 25, v => v + " %");
        _swap.Text = "Swap directions (gas = up, brake = down)"; _swap.AutoSize = true;
        _both.Text = "Press both pedals = centre pointer + flash"; _both.AutoSize = true;
        right.Controls.Add(_swap); right.Controls.Add(_both);

        right.Controls.Add(Theme.Heading("D-pad pointer"));
        _dstart = Slider(right, "Start speed (tap = tiny nudge)", 1, 40, v => $"{v * 10} px/s");
        _dspeed = Slider(right, "Top speed", 1, 40, v => $"{v * 50} px/s");
        _dramp = Slider(right, "Time to reach top speed", 2, 40, v => (v / 10.0).ToString("0.0") + " s");

        right.Controls.Add(Theme.Heading("D-pad arrows (menus, lists, text)"));
        _rdelay = Slider(right, "Hold before repeating", 15, 100, v => $"{v * 10} ms");
        _rrate = Slider(right, "Repeat speed", 2, 30, v => $"{v} per second");

        right.Controls.Add(Theme.Heading("Scrolling"));
        _scroll = Slider(right, "Scroll speed", 1, 15, v => v.ToString());
        var scrollList = new ListBox { Width = 340, Height = 120, IntegralHeight = false };
        for (int i = 1; i <= 300; i++) scrollList.Items.Add($"  Scroll test line {i}: hold CAM and turn, or use the clutch");
        right.Controls.Add(scrollList);

        var reset = new PillButton { Text = "Reset tuning to defaults", Width = 340, Margin = new Padding(0, 16, 0, 0) };
        reset.Click += (_, _) => { CopyTuning(new Settings(), _settings()); Save(); LoadValues(); };
        right.Controls.Add(reset);

        var testBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 150, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Bg, Padding = new Padding(0, 12, 0, 0) };
        var btnRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, BackColor = Theme.Bg, Margin = new Padding(0) };
        _startBtn.Text = "Start target test"; _startBtn.Width = 200; _startBtn.Tag = "primary";
        _startBtn.Click += (_, _) => StartTest();
        _applyBtn.Text = "Apply suggestion"; _applyBtn.Width = 180; _applyBtn.Enabled = false;
        _applyBtn.Click += (_, _) => ApplySuggestion();
        btnRow.Controls.Add(_startBtn); btnRow.Controls.Add(_applyBtn);
        _stats.AutoSize = true; _stats.MaximumSize = new Size(820, 0); _stats.Margin = new Padding(0, 10, 0, 0);
        _stats.Text = "15 targets. Click each one. WheelDesk measures speed and overshoot for side-to-side, moving down and " +
                      "moving up separately, then suggests settings for the wheel, each pedal or the D-pad.";
        testBar.Controls.Add(btnRow); testBar.Controls.Add(_stats);
        canvasHost.Controls.Add(testBar);

        _all = new[] { _sens, _accel, _gSpeed, _gCurve, _gDead, _bSpeed, _bCurve, _bDead, _scroll, _dspeed, _dramp, _dstart, _rdelay, _rrate };
        Theme.Apply(this);
        Theme.EndForm(this);
        _stats.ForeColor = Theme.Muted;
        LoadValues();
        _mode.SelectedIndexChanged += (_, _) => Changed();
        _layout.SelectedIndexChanged += (_, _) => Changed();
        _clicks.SelectedIndexChanged += (_, _) =>
        {
            if (_loading) return;
            _settings().ApplyClickLayout(Settings.ClickLayouts[Math.Max(0, _clicks.SelectedIndex)].id);
            Save();
        };
        foreach (var t in _all) t.ValueChanged += (_, _) => Changed();
        _swap.CheckedChanged += (_, _) => Changed();
        _both.CheckedChanged += (_, _) => Changed();

        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
        FormClosed += (_, _) => _timer.Stop();
        Activated += (_, _) => LoadValues();
    }

    private static SleekSlider Slider(Control parent, string label, int min, int max, Func<int, string> fmt)
    {
        var t = new SleekSlider { Minimum = min, Maximum = max, Text = label, Format = fmt, Width = 340, Margin = new Padding(0, 2, 0, 2) };
        parent.Controls.Add(t);
        return t;
    }

    private static void SetVal(SleekSlider t, double v) => t.Value = (int)Math.Clamp(Math.Round(v), t.Minimum, t.Maximum);

    private static void CopyTuning(Settings from, Settings to)
    {
        to.WheelMode = from.WheelMode; to.WheelSensitivity = from.WheelSensitivity; to.WheelAccel = from.WheelAccel;
        to.WheelVelocitySpeed = from.WheelVelocitySpeed;
        to.GasSpeed = from.GasSpeed; to.GasCurve = from.GasCurve; to.GasDeadzone = from.GasDeadzone;
        to.BrakeSpeed = from.BrakeSpeed; to.BrakeCurve = from.BrakeCurve; to.BrakeDeadzone = from.BrakeDeadzone;
        to.DpadSpeed = from.DpadSpeed; to.DpadRamp = from.DpadRamp; to.ScrollSpeed = from.ScrollSpeed;
        to.DpadStartSpeed = from.DpadStartSpeed; to.ArrowRepeatDelay = from.ArrowRepeatDelay; to.ArrowRepeatRate = from.ArrowRepeatRate;
    }

    private void LoadValues()
    {
        _loading = true;
        var s = _settings();
        _mode.SelectedIndex = s.WheelMode == "Velocity" ? 1 : 0;
        _layout.SelectedIndex = Math.Max(0, Array.FindIndex(Settings.PointerLayouts, l => l.id == s.PointerLayout));
        _clicks.SelectedIndex = Math.Max(0, Array.FindIndex(Settings.ClickLayouts, l => l.id == s.ClickButtons));
        SetVal(_sens, s.WheelSensitivity * 4);
        SetVal(_accel, s.WheelAccel * 10);
        SetVal(_gSpeed, s.GasSpeed / 100); SetVal(_gCurve, s.GasCurve * 10); SetVal(_gDead, s.GasDeadzone * 100);
        SetVal(_bSpeed, s.BrakeSpeed / 100); SetVal(_bCurve, s.BrakeCurve * 10); SetVal(_bDead, s.BrakeDeadzone * 100);
        SetVal(_scroll, s.ScrollSpeed);
        SetVal(_dspeed, s.DpadSpeed / 50); SetVal(_dramp, s.DpadRamp * 10); SetVal(_dstart, s.DpadStartSpeed / 10);
        SetVal(_rdelay, s.ArrowRepeatDelay / 10.0); SetVal(_rrate, s.ArrowRepeatRate);
        _swap.Checked = s.SwapPedals;
        _both.Checked = s.BothPedalsCentre;
        _loading = false;
    }

    private void Changed()
    {
        if (_loading) return;
        var s = _settings();
        s.WheelMode = _mode.SelectedIndex == 1 ? "Velocity" : "Delta";
        s.PointerLayout = Settings.PointerLayouts[Math.Max(0, _layout.SelectedIndex)].id;
        s.WheelSensitivity = _sens.Value / 4.0;
        s.WheelVelocitySpeed = 300 * s.WheelSensitivity;
        s.WheelAccel = _accel.Value / 10.0;
        s.GasSpeed = _gSpeed.Value * 100; s.GasCurve = _gCurve.Value / 10.0; s.GasDeadzone = _gDead.Value / 100.0;
        s.BrakeSpeed = _bSpeed.Value * 100; s.BrakeCurve = _bCurve.Value / 10.0; s.BrakeDeadzone = _bDead.Value / 100.0;
        s.ScrollSpeed = _scroll.Value;
        s.DpadSpeed = _dspeed.Value * 50; s.DpadRamp = _dramp.Value / 10.0; s.DpadStartSpeed = _dstart.Value * 10;
        s.ArrowRepeatDelay = _rdelay.Value * 10; s.ArrowRepeatRate = _rrate.Value;
        s.SwapPedals = _swap.Checked;
        s.BothPedalsCentre = _both.Checked;
        Save();
    }

    private void Save() { try { _settings().Save(); } catch { } }

    private void SetApplyPrimary(bool on)
    {
        _applyBtn.Enabled = on;
        _applyBtn.Tag = on ? "primary" : null;
        Theme.Apply(_applyBtn.Parent!);
    }

    // ---------------- test ----------------
    private void StartTest()
    {
        _results.Clear(); _misses = 0; _trial = 0; _testing = true; _suggestion = null; _suggestionText = "";
        SetApplyPrimary(false);
        _startBtn.Text = "Restart test";
        NextTarget();
        UpdateStats();
    }

    private void NextTarget()
    {
        _radius = (int)(Radii[_trial % Radii.Length] * Theme.Factor(_canvas));
        var cur = _canvas.PointToClient(Cursor.Position);
        int m = (int)(60 * Theme.Factor(_canvas)), guard = 0;
        PointF t;
        do
        {
            t = new PointF(_rng.Next(m, Math.Max(m + 1, _canvas.Width - m)), _rng.Next(m, Math.Max(m + 1, _canvas.Height - m)));
        } while ((Dist(t, cur) < Math.Min(_canvas.Width, _canvas.Height) * 0.35 || Math.Abs(t.Y - cur.Y) < 80) && ++guard < 60);
        _target = t;
        _targetBelow = t.Y > cur.Y;
        _trialStart = DateTime.Now;
        _path = 0; _straight = Math.Max(1, Dist(_target, cur) - _radius);
        _xDir = _yDir = 0; _xRun = _yRun = 0; _xRev = _yRev = 0;
        _hasLast = false;
        _trail.Clear();
        _canvas.Invalidate();
    }

    private static double Dist(PointF a, PointF b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private void OnTick()
    {
        _meters.Invalidate();
        var p = _canvas.PointToClient(Cursor.Position);
        if (!_canvas.ClientRectangle.Contains(p)) { _hasLast = false; return; }
        if (_hasLast && p != _last)
        {
            int dx = p.X - _last.X, dy = p.Y - _last.Y;
            _path += Math.Sqrt(dx * dx + dy * dy);
            Track(dx, ref _xDir, ref _xRun, ref _xRev);
            Track(dy, ref _yDir, ref _yRun, ref _yRev);
            _trail.Add(p);
            if (_trail.Count > 400) _trail.RemoveAt(0);
            _canvas.Invalidate();
        }
        _last = p; _hasLast = true;
    }

    /// <summary>Counts direction reversals bigger than a few pixels (= overshoot corrections).</summary>
    private static void Track(int d, ref int dir, ref double run, ref int rev)
    {
        if (d == 0) return;
        int sgn = Math.Sign(d);
        if (dir == 0) { run += Math.Abs(d); if (run > 4) { dir = sgn; run = 0; } return; }
        if (sgn == dir) { run = 0; return; }
        run += Math.Abs(d);
        if (run > 6) { rev++; dir = sgn; run = 0; }
    }

    private void CanvasMouseDown(object? sender, MouseEventArgs e)
    {
        if (!_testing || e.Button != MouseButtons.Left) return;
        if (Dist(_target, e.Location) > _radius) { _misses++; _canvas.Invalidate(); UpdateStats(); return; }
        _results.Add(new TrialResult((DateTime.Now - _trialStart).TotalSeconds, _path / _straight, _xRev, _yRev, _targetBelow));
        _trial++;
        if (_trial >= Trials) { _testing = false; Finish(); _canvas.Invalidate(); }
        else NextTarget();
        UpdateStats();
    }

    private static double Avg(IEnumerable<TrialResult> r, Func<TrialResult, double> f) { var l = r.ToList(); return l.Count == 0 ? 0 : l.Average(f); }

    private void UpdateStats()
    {
        _stats.ForeColor = Theme.Text;
        if (_results.Count == 0) { _stats.Text = $"Target 1 of {Trials}. Go!"; return; }
        _stats.Text = (_testing ? $"Target {_trial + 1} of {Trials}     " : "Finished     ") +
                      $"Avg time {Avg(_results, r => r.Seconds):0.00} s     Misses {_misses}     Path efficiency {100 / Math.Max(1, Avg(_results, r => r.PathRatio)):0}%\n" +
                      $"Overshoots per target:  side-to-side {Avg(_results, r => r.XRev):0.0}     going down {Avg(_results.Where(r => r.Below), r => r.YRev):0.0}     going up {Avg(_results.Where(r => !r.Below), r => r.YRev):0.0}" +
                      (_suggestionText.Length > 0 && !_testing ? "\n\n" + _suggestionText : "");
    }

    private void Finish()
    {
        var s = _settings();
        var r = _results.Skip(2).ToList(); // first two are warm-up
        if (r.Count == 0) r = _results;
        double t = Avg(r, x => x.Seconds);
        bool slow = t > 1.6;
        double miss = _misses / (double)Trials;
        double xr = Avg(r, x => x.XRev);
        double down = Avg(r.Where(x => x.Below), x => x.YRev), up = Avg(r.Where(x => !x.Below), x => x.YRev);
        var n = new Settings(); CopyTuning(s, n);
        var notes = new List<string>();

        void PedalAdvice(double rev, bool isGas, string dir)
        {
            string name = isGas ? "Gas" : "Brake";
            if (rev > 1.4)
            {
                if (isGas) { n.GasSpeed *= 0.8; n.GasCurve = Math.Min(4, n.GasCurve + 0.3); }
                else { n.BrakeSpeed *= 0.8; n.BrakeCurve = Math.Min(4, n.BrakeCurve + 0.3); }
                notes.Add($"{name} ({dir}) overshoots: slower, finer curve.");
            }
            else if (rev < 0.5 && slow)
            {
                if (isGas) n.GasSpeed *= 1.2; else n.BrakeSpeed *= 1.2;
                notes.Add($"{name} ({dir}) is precise but slow: faster.");
            }
            else notes.Add($"{name} ✓");
        }

        void DpadAdvice(double rev, string what)
        {
            if (rev > 1.4 || miss > 0.4) { n.DpadSpeed *= 0.8; n.DpadRamp = Math.Min(4, n.DpadRamp + 0.3); notes.Add($"D-pad overshoots {what}: slower, gentler ramp."); }
            else if (rev < 0.5 && slow) { n.DpadSpeed *= 1.25; n.DpadRamp = Math.Max(0.2, n.DpadRamp - 0.1); notes.Add("D-pad is precise but slow: faster."); }
            else notes.Add("D-pad ✓");
        }

        if (s.DpadHorizontal && !s.WheelMovesPointer) DpadAdvice(xr, "side-to-side");
        else if (xr > 1.4 || miss > 0.4) { n.WheelSensitivity *= 0.8; if (n.WheelAccel > 0.6) n.WheelAccel -= 0.3; notes.Add("Wheel overshoots: lower sensitivity and acceleration."); }
        else if (xr < 0.5 && slow) { n.WheelSensitivity *= 1.25; notes.Add("Wheel is precise but slow: more sensitivity."); }
        else notes.Add("Wheel ✓");

        if (s.DpadVertical && !s.PedalsMovePointer) DpadAdvice(Math.Max(down, up), "up/down");
        else
        {
            bool gasDown = !s.SwapPedals;
            PedalAdvice(down, gasDown, "down");
            PedalAdvice(up, !gasDown, "up");
        }

        n.WheelSensitivity = Math.Clamp(n.WheelSensitivity, 0.25, 10);
        n.GasSpeed = Math.Clamp(n.GasSpeed, 300, 6000); n.BrakeSpeed = Math.Clamp(n.BrakeSpeed, 300, 6000);
        n.DpadSpeed = Math.Clamp(n.DpadSpeed, 50, 2000);
        bool changed = Math.Abs(n.WheelSensitivity - s.WheelSensitivity) > 0.01 || Math.Abs(n.WheelAccel - s.WheelAccel) > 0.01 ||
                       Math.Abs(n.GasSpeed - s.GasSpeed) > 1 || Math.Abs(n.BrakeSpeed - s.BrakeSpeed) > 1 ||
                       Math.Abs(n.GasCurve - s.GasCurve) > 0.01 || Math.Abs(n.BrakeCurve - s.BrakeCurve) > 0.01 ||
                       Math.Abs(n.DpadSpeed - s.DpadSpeed) > 1 || Math.Abs(n.DpadRamp - s.DpadRamp) > 0.01;
        _suggestion = changed ? n : null;
        _suggestionText = "Suggestion:  " + string.Join("   ", notes) + (changed ? "\nClick “Apply suggestion”, then run the test again." : "\nEverything looks well tuned.");
        SetApplyPrimary(changed);
    }

    private void ApplySuggestion()
    {
        if (_suggestion == null) return;
        var s = _settings();
        CopyTuning(_suggestion, s);
        s.WheelVelocitySpeed = 300 * s.WheelSensitivity;
        Save(); LoadValues();
        _suggestion = null; _suggestionText = "";
        SetApplyPrimary(false);
        _stats.Text = "Applied. Run the test again to check.";
    }

    // ---------------- painting ----------------
    private void PaintCanvas(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var grid = new Pen(Color.FromArgb(30, 30, 36));
        for (int x = 0; x < _canvas.Width; x += 40) g.DrawLine(grid, x, 0, x, _canvas.Height);
        for (int y = 0; y < _canvas.Height; y += 40) g.DrawLine(grid, 0, y, _canvas.Width, y);

        if (_trail.Count > 1)
        {
            using var tp = new Pen(Color.FromArgb(110, Theme.Accent), 2.5f) { LineJoin = LineJoin.Round };
            g.DrawLines(tp, _trail.ToArray());
        }

        using var big = new Font("Segoe UI Variable Display", 13f);
        using var muted = new SolidBrush(Theme.Muted);
        if (_testing)
        {
            for (int i = 3; i >= 1; i--)
            {
                using var glow = new SolidBrush(Color.FromArgb(18 * i, 255, 170, 0));
                float rr = _radius + i * 6;
                g.FillEllipse(glow, _target.X - rr, _target.Y - rr, rr * 2, rr * 2);
            }
            using var ring = new SolidBrush(Color.FromArgb(255, 170, 0));
            using var core = new SolidBrush(Color.FromArgb(255, 240, 200));
            g.FillEllipse(ring, _target.X - _radius, _target.Y - _radius, _radius * 2, _radius * 2);
            g.FillEllipse(core, _target.X - _radius / 3f, _target.Y - _radius / 3f, _radius * 2 / 3f, _radius * 2 / 3f);
            g.DrawString($"{_trial + 1} / {Trials}", big, muted, 16, 12);
        }
        else
        {
            g.DrawString(_results.Count == Trials ? "Test finished. Results are below."
                : "Free play: move around to feel your settings, then press “Start target test”.", big, muted, 16, 12);
        }
    }

    private void PaintMeters(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Bg);
        float k = Theme.Factor(_meters);
        int x0 = (int)(96 * k), w = _meters.Width - x0 - 4, y = (int)(4 * k);
        int barH = (int)(12 * k), step = (int)(26 * k);
        using var bg = new SolidBrush(Theme.Surface2);
        using var acc = new SolidBrush(Theme.Accent);
        using var red = new SolidBrush(Theme.Warn);
        using var grn = new SolidBrush(Theme.Good);
        using var txt = new SolidBrush(Theme.Text);
        using var f = new Font("Segoe UI Variable Text", 9f);

        void Bar(string label, double v, bool centered, Brush b)
        {
            g.DrawString(label, f, txt, 0, y + 1);
            int by = y + (int)(4 * k);
            g.FillRectangle(bg, x0, by, w, barH);
            if (centered)
            {
                int c = x0 + w / 2, len = (int)(Math.Clamp(v, -1, 1) * w / 2);
                g.FillRectangle(b, Math.Min(c, c + len), by, Math.Abs(len), barH);
                using var cp = new Pen(Theme.Muted); g.DrawLine(cp, c, y + 1, c, by + barH + 3);
            }
            else g.FillRectangle(b, x0, by, (int)(Math.Clamp(v, 0, 1) * w), barH);
            y += step;
        }

        var s = _settings();
        Bar("Steering", _engine.LiveSteer, true, acc);
        Bar(s.SwapPedals ? "Gas  ↑" : "Gas  ↓", _engine.LiveGas, false, grn);
        Bar(s.SwapPedals ? "Brake  ↓" : "Brake  ↑", _engine.LiveBrake, false, red);
        Bar("Scroll", _engine.LiveScroll, true, acc);
        using var st = new SolidBrush(_engine.Paused ? Theme.Warn : Theme.Good);
        g.FillEllipse(st, 0, y + 6 * k, 10 * k, 10 * k);
        g.DrawString(_engine.Paused ? "Paused (hold MENU 1.5 s to resume)" : "Active", f, txt, 16 * k, y + 2 * k);
    }
}
