using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WheelDesk;

public sealed class SettingsForm : Form
{
    private readonly HidInput _hid;
    private readonly Engine _engine;
    private Settings _s;
    private readonly Action<Settings> _replaceSettings;
    private readonly Action _openTestpad;

    private readonly DataGridView _grid = new();
    private readonly TextBox _live = new();
    private readonly Label _prompt = new();
    private readonly Button _skip = new() { Text = "Skip", Visible = false };
    private readonly Button _cancelLearn = new() { Text = "Stop", Visible = false };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };

    // learning state
    private string? _learnAction;
    private List<DeviceState>? _baseline;
    private DateTime _learnStarted, _thresholdAt;
    private double _bestDev;
    private (string dev, string devName, string ctl, double rest, double extreme)? _bestAxis;
    private readonly Queue<string> _wizard = new();
    private int _liveTick;

    public SettingsForm(HidInput hid, Engine engine, Settings s, Action<Settings> replaceSettings, Action openTestpad)
    {
        Theme.BeginForm(this);
        _hid = hid; _engine = engine; _s = s; _replaceSettings = replaceSettings; _openTestpad = openTestpad;
        Text = "WheelDesk settings";
        Size = new Size(1180, 820);
        MinimumSize = new Size(980, 660);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = TrayApp.MakeIcon();

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterDistance = 760, SplitterWidth = 1 };
        Controls.Add(split);
        Controls.Add(Theme.Header("WheelDesk", "Your Moza R3 as a mouse and keyboard. Everything saves automatically."));

        // ---- prompt bar ----
        var top = new Panel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(14, 8, 8, 8), BackColor = Color.FromArgb(22, 44, 72), Margin = new Padding(0) };
        _prompt.Dock = DockStyle.Fill;
        _prompt.TextAlign = ContentAlignment.MiddleLeft;
        _prompt.ForeColor = Color.FromArgb(200, 225, 255);
        _prompt.Font = new Font("Segoe UI Variable Text", 10.5f, FontStyle.Bold);
        _prompt.Text = "The Moza R3 layout is already active. Only click Learn on a row if a button does the wrong thing.";
        _skip.Dock = DockStyle.Right; _skip.Width = 80;
        _cancelLearn.Dock = DockStyle.Right; _cancelLearn.Width = 80;
        top.Controls.Add(_prompt); top.Controls.Add(_skip); top.Controls.Add(_cancelLearn);
        _skip.Click += (_, _) => FinishLearn(null);
        _cancelLearn.Click += (_, _) => { _wizard.Clear(); FinishLearn(null); };

        // ---- grid ----
        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = false; _grid.AllowUserToDeleteRows = false; _grid.RowHeadersVisible = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.ReadOnly = false;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Action", HeaderText = "Action", ReadOnly = true, FillWeight = 42 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Input", HeaderText = "Wheel / pedal input", ReadOnly = true, FillWeight = 38 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Keys", HeaderText = "Keys (custom)", FillWeight = 18 });
        _grid.Columns.Add(new DataGridViewButtonColumn { Name = "Learn", HeaderText = "", Text = "Learn", UseColumnTextForButtonValue = true, FillWeight = 10 });
        _grid.Columns.Add(new DataGridViewButtonColumn { Name = "Clear", HeaderText = "", Text = "Clear", UseColumnTextForButtonValue = true, FillWeight = 10 });
        _grid.CellContentClick += Grid_CellContentClick;
        _grid.CellEndEdit += (_, e) =>
        {
            if (e.ColumnIndex != 2) return;
            if (BindingAt(e.RowIndex) is not { } b) return;
            if (Actions.IsCustom(b.Action)) { b.Keys = Convert.ToString(_grid.Rows[e.RowIndex].Cells[2].Value) ?? ""; Save(); }
        };

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(0, 10, 0, 0) };
        var quick = new Button { Text = "Remap everything", Width = 160, Height = 34 };
        quick.Click += (_, _) => StartWizard();
        var reset = new Button { Text = "Reset to defaults", Width = 160, Height = 34 };
        reset.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Go back to the built-in Moza R3 layout and default settings?", "WheelDesk", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            _s = Settings.Defaults(); _s.FirstRunDone = true; _replaceSettings(_s); Save(); FillGrid(); LoadOptions();
        };
        var close = new Button { Text = "Done", Width = 120, Height = 34, Tag = "primary" };
        close.Click += (_, _) => Close();
        buttons.Controls.AddRange(new Control[] { quick, reset, close });

        split.Panel1.Controls.Add(_grid);
        split.Panel1.Controls.Add(buttons);
        split.Panel1.Controls.Add(top);

        // ---- options + live view ----
        split.Panel1.Padding = new Padding(20, 0, 12, 16);
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(16, 0, 16, 16), AutoScroll = true };
        split.Panel2.Controls.Add(right);
        BuildOptions(right);

        _live.Multiline = true; _live.ReadOnly = true; _live.ScrollBars = ScrollBars.Vertical;
        _live.Font = new Font("Cascadia Mono", 9f); _live.Dock = DockStyle.Fill; _live.Height = 220;
        right.Controls.Add(Theme.Heading("Live input (what Windows sees)"));
        right.Controls.Add(_live);
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        FillGrid();
        Theme.Apply(this);
        Theme.EndForm(this);
        top.BackColor = Color.FromArgb(22, 44, 72);
        Activated += (_, _) => LoadOptions();
        _timer.Tick += (_, _) => OnTimer();
        _timer.Start();
        FormClosed += (_, _) => { _timer.Stop(); _engine.LearningPaused = false; };
    }

    // ---------- options ----------
    private CheckBox _fs = new(), _nav = new(), _autostart = new(), _swap = new();
    private bool _loadingOpts;
    private readonly ComboBox _layout = new(), _clicks = new(), _modeBox = new();
    private readonly CheckBox _both = new(), _autoKb = new(), _menu = new();
    private TextBox _apps = new();

    private void BuildOptions(TableLayoutPanel p)
    {
        Label L(string t, bool bold = false) => bold ? Theme.Heading(t) :
            new() { Text = t, AutoSize = true, MaximumSize = new Size(340, 0), ForeColor = Theme.Muted, Font = Theme.Small, Margin = new Padding(0, 4, 0, 4) };

        // 1. mode first: everything below depends on it
        p.Controls.Add(L("Mode  ·  START switches", true));
        _modeBox.DropDownStyle = ComboBoxStyle.DropDownList; _modeBox.Width = 330;
        _modeBox.Items.AddRange(new object[] { "Mouse mode: drive the pointer", "Console mode: D-pad jumps between elements" });
        p.Controls.Add(_modeBox);

        // 2. mouse mode
        p.Controls.Add(L("Mouse mode: what moves the pointer", true));
        _layout.DropDownStyle = ComboBoxStyle.DropDownList; _layout.Width = 330;
        foreach (var l in Settings.PointerLayouts) _layout.Items.Add(l.label);
        p.Controls.Add(_layout);
        p.Controls.Add(L("In the D-pad and hybrid layouts the D-pad moves the pointer instead of sending arrow keys."));
        p.Controls.Add(L("Mouse mode: which buttons click", true));
        _clicks.DropDownStyle = ComboBoxStyle.DropDownList; _clicks.Width = 330;
        foreach (var l in Settings.ClickLayouts) _clicks.Items.Add(l.label);
        p.Controls.Add(_clicks);
        _swap.Text = "Swap pedals (gas = pointer up, brake = pointer down)"; _swap.AutoSize = true;
        _both.Text = "Press both pedals = centre pointer + flash"; _both.AutoSize = true;
        p.Controls.Add(_swap); p.Controls.Add(_both);

        // 3. console mode
        p.Controls.Add(L("Console mode", true));
        p.Controls.Add(L("The D-pad highlights the next button, link, tab or field, A selects, B goes back, the wheel and pedals scroll, the paddles switch tabs."));
        var ff = new Button { Text = "Fix Firefox for console mode", Width = 330 };
        ff.Click += (_, _) =>
        {
            int n = FirefoxFix.Apply();
            MessageBox.Show(this, n == 0 ? "No Firefox profile was found." :
                $"Turned on accessibility in {n} Firefox profile(s). Close and reopen Firefox for it to take effect.", "WheelDesk");
        };
        p.Controls.Add(ff);

        // 4. tuning
        p.Controls.Add(L("Tuning", true));
        var tune = new Button { Text = "Open tuning testpad…", Width = 330, Height = 36, Tag = "primary" };
        tune.Click += (_, _) => _openTestpad();
        p.Controls.Add(tune);
        p.Controls.Add(L("Steering, each pedal, D-pad speed, repeat rate and scrolling are tuned live in the testpad."));

        p.Controls.Add(L("Behaviour", true));
        _autoKb.Text = "Open the keyboard automatically in text boxes"; _autoKb.AutoSize = true;
        _menu.Text = "Menu mode: D-pad / A / B navigate Start, search, Alt+Tab and menus"; _menu.AutoSize = true;
        p.Controls.Add(_autoKb); p.Controls.Add(_menu);
        _nav.Text = "D-pad moves the keyboard highlight while it is open"; _nav.AutoSize = true;
        _fs.Text = "Pause automatically in full-screen games"; _fs.AutoSize = true;
        _autostart.Text = "Start WheelDesk with Windows"; _autostart.AutoSize = true;
        p.Controls.Add(_nav); p.Controls.Add(_fs); p.Controls.Add(_autostart);
        p.Controls.Add(L("Also pause while these apps are in front (exe names, ; separated):"));
        _apps.Multiline = true; _apps.Width = 330; _apps.Height = 56; _apps.ScrollBars = ScrollBars.Vertical;
        p.Controls.Add(_apps);

        LoadOptions();
        _swap.CheckedChanged += (_, _) => { if (!_loadingOpts) { _s.SwapPedals = _swap.Checked; Save(); } };
        _layout.SelectedIndexChanged += (_, _) => { if (!_loadingOpts) { _s.PointerLayout = Settings.PointerLayouts[Math.Max(0, _layout.SelectedIndex)].id; Save(); } };
        _both.CheckedChanged += (_, _) => { if (!_loadingOpts) { _s.BothPedalsCentre = _both.Checked; Save(); } };
        _modeBox.SelectedIndexChanged += (_, _) => { if (!_loadingOpts) { _s.NavMode = _modeBox.SelectedIndex == 1 ? "Console" : "Mouse"; Save(); } };
        _autoKb.CheckedChanged += (_, _) => { if (!_loadingOpts) { _s.AutoKeyboard = _autoKb.Checked; Save(); } };
        _menu.CheckedChanged += (_, _) => { if (!_loadingOpts) { _s.MenuMode = _menu.Checked; Save(); } };
        _clicks.SelectedIndexChanged += (_, _) =>
        {
            if (_loadingOpts) return;
            _s.ApplyClickLayout(Settings.ClickLayouts[Math.Max(0, _clicks.SelectedIndex)].id);
            Save(); FillGrid();
        };
        _nav.CheckedChanged += (_, _) => { if (_loadingOpts) return; _s.OskControllerNav = _nav.Checked; Save(); };
        _fs.CheckedChanged += (_, _) => { if (_loadingOpts) return; _s.PauseInFullscreenGames = _fs.Checked; Save(); };
        _apps.Leave += (_, _) => { _s.PauseForApps = _apps.Text; Save(); };
        _autostart.CheckedChanged += (_, _) => { if (!_loadingOpts) SetAutostart(_autostart.Checked); };
    }

    private void LoadOptions()
    {
        _loadingOpts = true;
        _swap.Checked = _s.SwapPedals;
        _layout.SelectedIndex = Math.Max(0, Array.FindIndex(Settings.PointerLayouts, l => l.id == _s.PointerLayout));
        _clicks.SelectedIndex = Math.Max(0, Array.FindIndex(Settings.ClickLayouts, l => l.id == _s.ClickButtons));
        _both.Checked = _s.BothPedalsCentre;
        _autoKb.Checked = _s.AutoKeyboard;
        _modeBox.SelectedIndex = _s.IsConsole ? 1 : 0;
        _menu.Checked = _s.MenuMode;
        _nav.Checked = _s.OskControllerNav;
        _fs.Checked = _s.PauseInFullscreenGames;
        _apps.Text = _s.PauseForApps;
        _autostart.Checked = IsAutostart();
        _loadingOpts = false;
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool IsAutostart()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue("WheelDesk") != null;
    }
    public static void SetAutostart(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue("WheelDesk", $"\"{Environment.ProcessPath}\" --tray");
        else k.DeleteValue("WheelDesk", false);
    }

    private void Save()
    {
        try { _s.Save(); } catch (Exception ex) { _prompt.Text = "Could not save settings: " + ex.Message; }
    }

    // ---------- grid ----------
    private Binding? BindingAt(int row) =>
        row >= 0 && row < _grid.Rows.Count && _grid.Rows[row].Tag is string id ? _s.Get(id) : null;

    private int RowOf(string action)
    {
        foreach (DataGridViewRow r in _grid.Rows) if (r.Tag as string == action) return r.Index;
        return -1;
    }

    /// <summary>Fills the grid grouped by category, with a header row per group.</summary>
    private void FillGrid()
    {
        _grid.Rows.Clear();
        var headerFont = new Font(Theme.Small, FontStyle.Bold);
        var seen = new HashSet<string>();
        foreach (var (name, ids) in Actions.Categories.Append(("Other", Actions.All.Select(a => a.Id).ToArray())))
        {
            var items = ids.Where(id => Actions.ById.ContainsKey(id) && seen.Add(id)).ToList();
            if (items.Count == 0) continue;

            int h = _grid.Rows.Add(name.ToUpperInvariant(), "", "");
            var hr = _grid.Rows[h];
            hr.ReadOnly = true;
            hr.Height = Theme.Scale(_grid, 30);
            foreach (DataGridViewCell c in hr.Cells)
            {
                c.Style.BackColor = Theme.Bg; c.Style.SelectionBackColor = Theme.Bg;
                c.Style.ForeColor = Theme.Accent; c.Style.SelectionForeColor = Theme.Accent;
                c.Style.Font = headerFont;
            }
            // header rows have no buttons
            hr.Cells[3] = new DataGridViewTextBoxCell(); hr.Cells[4] = new DataGridViewTextBoxCell();
            hr.Cells[3].Style = hr.Cells[0].Style; hr.Cells[4].Style = hr.Cells[0].Style;

            foreach (var id in items)
            {
                var bnd = _s.Get(id);
                var def = Actions.ById[id];
                int i = _grid.Rows.Add("    " + def.Label, bnd.Input?.Describe() ?? "", Actions.IsCustom(id) ? bnd.Keys : def.DefaultKeys);
                var row = _grid.Rows[i];
                row.Tag = id;
                row.Cells[2].ReadOnly = !Actions.IsCustom(id);
                if (!Actions.IsCustom(id)) row.Cells[2].Style.ForeColor = Theme.Muted;
                if (def.Kind == ActionKind.Axis) row.Cells[0].Style.ForeColor = Color.FromArgb(120, 190, 255);
            }
        }
    }

    private void Grid_CellContentClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (BindingAt(e.RowIndex) is not { } b) return;
        if (e.ColumnIndex == 3) { _wizard.Clear(); StartLearn(b.Action); }
        if (e.ColumnIndex == 4) { b.Input = null; Save(); _grid.Rows[e.RowIndex].Cells[1].Value = ""; }
    }

    // ---------- learning ----------
    private void StartWizard()
    {
        _wizard.Clear();
        foreach (var a in Actions.All.Where(a => a.InQuickSetup)) _wizard.Enqueue(a.Id);
        NextWizardStep();
    }

    private void NextWizardStep()
    {
        if (_wizard.Count > 0) StartLearn(_wizard.Dequeue());
        else
        {
            _s.FirstRunDone = true; Save();
            _prompt.Text = "Done! Try it now. Fine-tune sensitivity on the right, or click Learn on any row.";
        }
    }

    private void StartLearn(string action)
    {
        var def = Actions.ById[action];
        _learnAction = action;
        _engine.LearningPaused = true;
        _baseline = _hid.Snapshot();
        _learnStarted = DateTime.Now;
        _thresholdAt = DateTime.MinValue;
        _bestDev = 0; _bestAxis = null;
        string hint = def.Hint.Length > 0 ? def.Hint : $"Press the button for “{def.Label}”";
        _prompt.Text = (_wizard.Count > 0 ? $"[{_wizard.Count} more after this]  " : "") + hint + "…";
        _skip.Visible = _cancelLearn.Visible = true;
        int row = RowOf(action);
        if (row >= 0) { _grid.ClearSelection(); _grid.Rows[row].Selected = true; _grid.FirstDisplayedScrollingRowIndex = Math.Max(0, row - 3); }
    }

    private void FinishLearn(InputRef? result)
    {
        if (_learnAction == null) return;
        string action = _learnAction;
        _learnAction = null;
        _skip.Visible = _cancelLearn.Visible = false;
        if (result != null)
        {
            _s.Get(action).Input = result;
            Save();
            int row = RowOf(action);
            if (row >= 0) _grid.Rows[row].Cells[1].Value = result.Describe();
            _prompt.Text = $"✔ {Actions.ById[action].Label} = {result.Describe()}";
        }
        else _prompt.Text = "Skipped.";

        if (_wizard.Count > 0)
        {
            // short pause so the button that was just learned isn't picked up again
            var t = new System.Windows.Forms.Timer { Interval = 700 };
            t.Tick += (_, _) => { t.Stop(); t.Dispose(); NextWizardStep(); };
            t.Start();
        }
        else
        {
            if (_s.Bindings.Any(b => b.Input != null)) { _s.FirstRunDone = true; Save(); }
            var t = new System.Windows.Forms.Timer { Interval = 600 };
            t.Tick += (_, _) => { t.Stop(); t.Dispose(); if (_learnAction == null) _engine.LearningPaused = false; };
            t.Start();
        }
    }

    private void OnTimer()
    {
        if (++_liveTick % 4 == 0) UpdateLive();
        if (_learnAction == null || _baseline == null) return;

        var def = Actions.ById[_learnAction];
        var now = _hid.Snapshot();
        if ((DateTime.Now - _learnStarted).TotalSeconds > 20) { _prompt.Text = "Nothing detected – skipped."; FinishLearn(null); return; }

        if (def.Kind == ActionKind.Button)
        {
            foreach (var d in now)
            {
                var b = _baseline.FirstOrDefault(x => x.Key == d.Key);
                foreach (var p in d.Pressed)
                    if (b == null || !b.Pressed.Contains(p))
                    {
                        FinishLearn(new InputRef { Device = d.Key, DeviceName = d.Name, Control = p });
                        return;
                    }
            }
            return;
        }

        // axis: find the axis that moved the most
        double threshold = _learnAction == "PointerX" ? 0.015 : 0.3;
        foreach (var d in now)
        {
            var b = _baseline.FirstOrDefault(x => x.Key == d.Key);
            if (b == null) continue;
            foreach (var kv in d.Axes)
            {
                if (!b.Axes.TryGetValue(kv.Key, out var rest)) continue;
                double dev = Math.Abs(kv.Value - rest);
                if (dev > _bestDev)
                {
                    _bestDev = dev;
                    _bestAxis = (d.Key, d.Name, kv.Key, rest, kv.Value);
                }
            }
        }
        if (_bestAxis == null || _bestDev < threshold) return;
        if (_thresholdAt == DateTime.MinValue) _thresholdAt = DateTime.Now;

        var ba = _bestAxis.Value;
        var cur = now.FirstOrDefault(x => x.Key == ba.dev);
        double curVal = cur != null && cur.Axes.TryGetValue(ba.ctl, out var cv) ? cv : ba.extreme;
        bool returned = Math.Abs(curVal - ba.rest) < _bestDev * 0.25;
        if (returned || (DateTime.Now - _thresholdAt).TotalSeconds > 3)
        {
            FinishLearn(new InputRef { Device = ba.dev, DeviceName = ba.devName, Control = ba.ctl, Rest = ba.rest, Full = ba.extreme });
        }
    }

    private void UpdateLive()
    {
        var sb = new StringBuilder();
        var devs = _hid.Snapshot();
        if (devs.Count == 0)
            sb.AppendLine("No game controller has sent input yet.\r\nMove the wheel or press a button.\r\n\r\nIf nothing shows up: make sure the R3\r\nis in PC mode (not Xbox mode) and\r\nconnected by USB.");
        foreach (var d in devs.OrderBy(d => d.Name))
        {
            sb.AppendLine($"■ {d.Name}  [{d.Key}]");
            foreach (var kv in d.Axes.OrderBy(k => k.Key))
            {
                int bars = (int)Math.Round(kv.Value * 20);
                string label = d.AxisNames.TryGetValue(kv.Key, out var n) ? n : kv.Key;
                sb.AppendLine($"  {label,-12} {new string('█', bars)}{new string('·', 20 - bars)} {kv.Value:0.000}");
            }
            var pressed = d.Pressed.Select(p => HidInput.ControlLabel(p)).ToList();
            sb.AppendLine("  Pressed: " + (pressed.Count == 0 ? "–" : string.Join(", ", pressed)));
            sb.AppendLine();
        }
        sb.AppendLine(_engine.Paused
            ? "Status: PAUSED" + (_engine.LearningPaused ? " (learning)" : _engine.AutoPaused ? $" ({_engine.AutoPauseReason})" : "")
            : "Status: active");
        if (_live.Text != sb.ToString()) _live.Text = sb.ToString();
    }
}
