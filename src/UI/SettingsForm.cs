using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WheelDesk;

/// <summary>
/// Settings in Material You style: a navigation rail on the left (Home, Buttons, Mouse, Console, Keyboard,
/// General, Devices) and one scrolling page per tab. Everything saves as soon as it changes.
/// </summary>
public sealed class SettingsForm : Form
{
    private readonly HidInput _hid;
    private readonly Engine _engine;
    private Settings _s;
    private readonly Action<Settings> _replaceSettings;
    private readonly Action _openTestpad, _openCheatSheet, _exitApp;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 40 };
    private readonly NavRail _rail = new();
    private readonly Panel _host = new() { Dock = DockStyle.Fill };
    private readonly List<FlowLayoutPanel> _pages = new();
    private bool _loading;
    private int _tick;

    public SettingsForm(HidInput hid, Engine engine, Settings s, Action<Settings> replaceSettings, Action openTestpad, Action openCheatSheet, Action exitApp)
    {
        Theme.BeginForm(this);
        _hid = hid; _engine = engine; _s = s; _replaceSettings = replaceSettings; _openTestpad = openTestpad; _openCheatSheet = openCheatSheet; _exitApp = exitApp;
        Text = "WheelDesk";
        Size = new Size(1180, 840);
        MinimumSize = new Size(760, 560);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = TrayApp.MakeIcon();
        BackColor = Theme.Bg;

        _host.BackColor = Theme.Bg;
        _host.Padding = new Padding(24, 16, 8, 0);
        Controls.Add(_host);
        Controls.Add(_rail);
        _rail.Add("", "Home");
        _rail.Add("", "Buttons");
        _rail.Add("", "Mouse");
        _rail.Add("", "Console");
        _rail.Add("", "Keyboard");
        _rail.Add("", "General");
        _rail.Add("", "Devices");

        BuildHome(); BuildButtons(); BuildMouse(); BuildConsole(); BuildKeyboard(); BuildGeneral(); BuildDevices();
        _rail.SelectedChanged += (_, _) => ShowPage(_rail.SelectedIndex);
        ShowPage(0);

        Theme.Apply(this);
        Theme.EndForm(this);
        _host.Resize += (_, _) => Responsive();
        Shown += (_, _) => { BuildEditor(); Responsive(); }; // rebuilt once the real monitor DPI is known
        DpiChanged += (_, _) => Responsive();
        Activated += (_, _) => LoadOptions();
        _timer.Tick += (_, _) => OnTimer();
        _timer.Start();
        FormClosed += (_, _) => { _timer.Stop(); StopListening(); _engine.LearningPaused = false; };
        LoadOptions();
    }

    // ---------- page plumbing ----------
    private FlowLayoutPanel NewPage(string title, string sub)
    {
        var p = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
            BackColor = Theme.Bg, Visible = false, Padding = new Padding(0, 4, 16, 24)
        };
        p.Controls.Add(M3.PageHeader(title, sub));
        _pages.Add(p);
        _host.Controls.Add(p);
        return p;
    }

    /// <summary>Opens on the Home page (tray icon, hold START).</summary>
    public void ShowHome() => ShowPage(0);

    private void ShowPage(int i)
    {
        for (int k = 0; k < _pages.Count; k++) _pages[k].Visible = k == i;
        if (_rail.SelectedIndex != i) _rail.SelectedIndex = i;
        if (i != 1) StopListening();
        Responsive();
    }

    /// <summary>Fits cards, rows and the wheel picture to the window width, at any DPI.</summary>
    private void Responsive()
    {
        float k = Theme.Factor(this);
        int w96 = (int)((_host.ClientSize.Width - _host.Padding.Horizontal - 40 * k) / k);
        w96 = Math.Clamp(w96, 420, 1040);
        foreach (var page in _pages)
        {
            page.SuspendLayout();
            foreach (Control c in page.Controls)
            {
                if (c is not Card card) continue;
                card.CardWidth = w96;
                int inner = w96 - 44;
                foreach (Control ch in card.Controls)
                {
                    switch (ch)
                    {
                        case SwitchRow sr: sr.SetWidth(inner); break;
                        case ChoiceList cl: cl.SetWidth(inner); break;
                        case WheelDiagram wd: wd.FitWidth(Theme.Scale(this, inner)); break;
                        case Label lb when lb.MaximumSize.Width > 0: lb.MaximumSize = new Size(Theme.Scale(this, inner), 0); break;
                        case FlowLayoutPanel fl when fl.Tag as string == "slots":
                            foreach (Control sc in fl.Controls) if (sc is Label l2 && l2.MaximumSize.Width > 0) l2.MaximumSize = new Size(Theme.Scale(this, inner), 0);
                            break;
                    }
                }
                card.PerformLayout();
            }
            page.ResumeLayout(true);
        }
    }

    private static Card NewCard() => new();

    private SwitchRow Switch(string title, string hint, Action<bool> set)
    {
        var r = new SwitchRow { Text = title, Hint = hint };
        r.CheckedChanged += (_, _) => { if (!_loading) { set(r.Checked); Save(); } };
        return r;
    }

    // ---------- Home ----------
    private readonly Label _status = new() { AutoSize = true, Font = new Font("Segoe UI Variable Display", 14f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 2) };
    private readonly Label _statusSub = M3.Hint("", 700);
    private SwitchRow _onSwitch = null!;
    private readonly Segmented _mode = new() { SegWidth = 170 };
    private readonly Label _modeHint = M3.Hint("", 700);

    private void BuildHome()
    {
        var p = NewPage("Home", "Your MOZA R3 as a mouse, keyboard and game-style navigator. Everything saves automatically.");

        var status = NewCard();
        status.Controls.Add(_status);
        status.Controls.Add(_statusSub);
        _onSwitch = new SwitchRow { Text = "WheelDesk is on", Hint = "Turn off before playing a game. Holding MENU for 1.5 seconds does the same." };
        _onSwitch.CheckedChanged += (_, _) => { if (!_loading) _engine.UserPaused = !_onSwitch.Checked; };
        status.Controls.Add(_onSwitch);
        p.Controls.Add(status);

        var mode = NewCard();
        mode.Controls.Add(M3.Section("Mode"));
        _mode.Items = new[] { "Mouse", "Console" };
        _mode.SelectedChanged += (_, _) =>
        {
            UpdateModeHint();
            if (_loading) return;
            _s.NavMode = _mode.SelectedIndex == 1 ? "Console" : "Mouse"; Save();
        };
        mode.Controls.Add(_mode);
        mode.Controls.Add(_modeHint);
        p.Controls.Add(mode);

        var quick = NewCard();
        quick.Controls.Add(M3.Section("Quick links"));
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0), BackColor = Theme.Surface };
        var sheet = new PillButton { Text = "Controls cheat sheet", Style = PillButton.Kind.Filled, Glyph = "", AutoSize = true };
        sheet.Click += (_, _) => _openCheatSheet();
        var tune = new PillButton { Text = "Tuning testpad", Glyph = "", AutoSize = true };
        tune.Click += (_, _) => _openTestpad();
        var buttons = new PillButton { Text = "Change a button", Glyph = "", AutoSize = true };
        buttons.Click += (_, _) => ShowPage(1);
        row.Controls.AddRange(new Control[] { sheet, tune, buttons });
        quick.Controls.Add(row);
        p.Controls.Add(quick);
    }

    private void UpdateModeHint() => _modeHint.Text = _mode.SelectedIndex == 1
        ? "Console mode: the D-pad jumps between buttons and links, A selects, B goes back, the paddles switch apps. START switches."
        : "Mouse mode: " + (Settings.PointerLayouts.FirstOrDefault(l => l.id == _s.PointerLayout).label ?? "") + " moves the pointer. START switches.";

    private void UpdateStatus()
    {
        var devs = _hid.Snapshot();
        int ignored = _hid.Snapshot(allDevices: true).Count - devs.Count;
        var wheel = devs.FirstOrDefault(d => d.HasHat) ?? devs.FirstOrDefault();
        if (wheel == null)
        {
            _status.Text = "●  No MOZA wheel found yet";
            _status.ForeColor = Theme.Warn;
            _statusSub.Text = "Move the wheel or press a button. If nothing happens, put the R3 in PC mode (hold S1 + S2) and check the USB cable." +
                (ignored > 0 ? $" {ignored} other controller(s) are ignored; switch them on in Devices if you want them." : "");
        }
        else
        {
            _status.Text = "●  " + (wheel.Name.Length > 0 ? wheel.Name : "Wheel") + " connected";
            _status.ForeColor = Theme.Good;
            _statusSub.Text = (devs.Count > 1 ? $"{devs.Count} MOZA devices in use (wheel base and pedals)." : "Ready.") +
                (ignored > 0 ? $" {ignored} other controller(s) ignored." : "");
        }
        if (_engine.AutoPaused) _statusSub.Text = $"Paused while {_engine.AutoPauseReason} is in front.";
        _loading = true; _onSwitch.Checked = !_engine.UserPaused; _loading = false;
    }

    // ---------- Buttons ----------
    private readonly WheelDiagram _wheel = new() { Clickable = true, Margin = new Padding(0, 0, 0, 8) };
    private readonly PillButton _listen = new() { Text = "Press a button to pick it", Glyph = "", AutoSize = true };
    private readonly Card _editor = NewCard();
    private string _control = "B9.1";
    private string _note = "";

    private sealed record Slot(string Title, string Suffix, Func<string, bool> Fits, string Hint);
    private static bool Ctx(string id) => id.StartsWith("Osk") || id.StartsWith("Nav") || id.StartsWith("Con") || id.StartsWith("Menu");
    private static readonly Slot[] Slots =
    {
        new("What it does", "", id => !Ctx(id) && !Engine.IsHold(id), "Its normal job, in Mouse and Console mode."),
        new("In Console mode", " (console)", id => id.StartsWith("Nav") || id.StartsWith("Con"), "Replaces the normal job while you're in Console mode."),
        new("While the keyboard is open", " (keyboard open)", id => id.StartsWith("Osk"), "Replaces the normal job while the on-screen keyboard is showing."),
        new("In Start, search, menus and Alt+Tab", " (in menus)", id => id.StartsWith("Menu"), "Replaces the normal job while one of these is open."),
        new("When held for 1.5 seconds", " (hold 1.5 s)", Engine.IsHold, "A long hold does this instead."),
    };

    private void BuildButtons()
    {
        var p = NewPage("Buttons", "Pick a button, then choose what it does. Click it in the picture, or press it on your wheel.");
        var pic = NewCard();
        _wheel.Describe = key => CheatSheetForm.Describe(key, _s);
        _wheel.ControlClicked += id => SelectControl(id);
        pic.Controls.Add(_wheel);
        _listen.Click += (_, _) => { if (_listening) StopListening(); else StartListening(); };
        pic.Controls.Add(_listen);
        p.Controls.Add(pic);
        p.Controls.Add(_editor);
        SelectControl(_control);
    }

    private void SelectControl(string control)
    {
        _control = control;
        _note = "";
        _wheel.SelectedControl = control;
        BuildEditor();
    }

    private IEnumerable<Binding> OnControl(string c) => _s.Bindings.Where(b =>
        b.Input != null && (b.Input.Control == c || (b.Input.Alternatives?.Contains(c) ?? false)));

    private void BuildEditor()
    {
        _editor.SuspendLayout();
        foreach (Control c in _editor.Controls.Cast<Control>().ToList()) { _editor.Controls.Remove(c); c.Dispose(); }
        string name = MozaR3Preset.NameOf(_control);
        _editor.Controls.Add(M3.Section(name));
        _editor.Controls.Add(M3.Hint(HidInput.ControlLabel(_control) + (_note.Length > 0 ? "  ·  " + _note : "")));

        var on = OnControl(_control).ToList();
        foreach (var slot in Slots)
        {
            var current = on.FirstOrDefault(b => slot.Fits(b.Action));
            var choices = Actions.All.Where(a => a.Kind == ActionKind.Button && slot.Fits(a.Id)).ToList();
            if (choices.Count == 0) continue;

            var box = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 4), BackColor = Theme.Surface, Tag = "slots" };
            box.Controls.Add(new Label { Text = slot.Title, AutoSize = true, Font = M3.Label, ForeColor = Theme.Text, Margin = new Padding(0, 0, 0, 4) });

            var combo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = Theme.Scale(this, 460),
                BackColor = Theme.Surface2, ForeColor = Theme.Text, Font = M3.Body, Margin = new Padding(0, 0, 0, 4),
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Theme.Scale(this, 28), MaxDropDownItems = 14
            };
            var items = new List<(string? id, string text)> { (null, "Nothing") };
            foreach (var (cat, ids) in Actions.Categories)
                foreach (var id in ids.Where(i => choices.Any(c => c.Id == i)))
                    items.Add((id, Actions.ById[id].Label + "   ·   " + cat));
            foreach (var a in choices.Where(c => items.All(i => i.id != c.Id))) items.Add((a.Id, a.Label));
            foreach (var it in items) combo.Items.Add(it.text);
            combo.SelectedIndex = Math.Max(0, items.FindIndex(i => i.id == current?.Action));
            combo.DrawItem += (_, e) =>
            {
                if (e.Index < 0) return;
                bool sel = (e.State & DrawItemState.Selected) != 0;
                using var bg = new SolidBrush(sel ? Theme.Tonal : Theme.Surface2);
                e.Graphics.FillRectangle(bg, e.Bounds);
                string t = items[e.Index].text;
                int dot = t.IndexOf("   ·   ", StringComparison.Ordinal);
                using var tb = new SolidBrush(Theme.Text);
                using var mb = new SolidBrush(Theme.Faint);
                var r = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
                var fmt = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
                if (dot > 0 && (e.State & DrawItemState.ComboBoxEdit) == 0)
                {
                    string main = t[..dot], cat = t[(dot + 7)..];
                    var ms = e.Graphics.MeasureString(main, M3.Body);
                    e.Graphics.DrawString(main, M3.Body, tb, r, fmt);
                    e.Graphics.DrawString(cat, M3.Support, mb, new Rectangle(r.X + (int)ms.Width + 10, r.Y, Math.Max(0, r.Width - (int)ms.Width - 10), r.Height), fmt);
                }
                else e.Graphics.DrawString(dot > 0 ? t[..dot] : t, M3.Body, tb, r, fmt);
            };
            box.Controls.Add(combo);

            string? curId = current?.Action;
            var hint = M3.Hint(curId != null ? ActionHelp.For(curId) : slot.Hint, 700);
            hint.MaximumSize = new Size(Theme.Scale(this, 700), 0);
            box.Controls.Add(hint);

            if (curId != null && Actions.IsCustom(curId))
            {
                var keys = new TextBox { Text = _s.Get(curId).Keys, Width = Theme.Scale(this, 300), BackColor = Theme.Surface2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "Keys, for example Ctrl+Shift+T" };
                keys.Leave += (_, _) => { _s.Get(curId).Keys = keys.Text; Save(); };
                box.Controls.Add(keys);
            }

            combo.SelectedIndexChanged += (_, _) =>
            {
                var pick = items[Math.Max(0, combo.SelectedIndex)].id;
                BeginInvoke(() => Assign(slot, current, pick));
            };
            _editor.Controls.Add(box);
        }
        _editor.ResumeLayout(true);
        Responsive();
    }

    private void Assign(Slot slot, Binding? current, string? pick)
    {
        if (current?.Action == pick) return;
        _note = "";
        if (current != null) current.Input = null;
        if (pick != null)
        {
            var b = _s.Get(pick);
            if (b.Input != null && !string.IsNullOrEmpty(b.Input.Control) && !b.Input.Control.StartsWith("A"))
                _note = $"“{Actions.ById[pick].Label}” moved here from {MozaR3Preset.NameOf(b.Input.Control)}";
            b.Input = MozaR3Preset.ForControl(_control, MozaR3Preset.NameOf(_control) + slot.Suffix);
        }
        Save();
        _wheel.Invalidate();
        BuildEditor();
    }

    // pick a button by pressing it
    private bool _listening, _resumeWhenReleased;
    private HashSet<string> _baseline = new();
    private DateTime _listenStart;

    private static HashSet<string> Pressed(List<DeviceState> devs) =>
        devs.SelectMany(d => d.Pressed).Where(p => p.StartsWith("B") || p.StartsWith("H")).ToHashSet();

    private void StartListening()
    {
        _listening = true; _listenStart = DateTime.Now;
        _engine.LearningPaused = true;
        _baseline = Pressed(_hid.Snapshot());
        _listen.Text = "Listening… press any wheel button"; _listen.Style = PillButton.Kind.Filled;
        _listen.Width = _listen.GetPreferredSize(Size.Empty).Width; _listen.Invalidate();
    }

    private void StopListening()
    {
        if (!_listening) return;
        _listening = false; _resumeWhenReleased = true;
        _listen.Text = "Press a button to pick it"; _listen.Style = PillButton.Kind.Tonal;
        _listen.Width = _listen.GetPreferredSize(Size.Empty).Width; _listen.Invalidate();
    }

    private void Listen()
    {
        var now = Pressed(_hid.Snapshot());
        if (_listening)
        {
            var fresh = now.Except(_baseline).FirstOrDefault();
            _baseline.IntersectWith(now); // a released button can be picked next time
            if (fresh != null) { StopListening(); SelectControl(fresh); }
            else if ((DateTime.Now - _listenStart).TotalSeconds > 15) StopListening();
        }
        else if (_resumeWhenReleased && now.Count == 0)
        {
            // wait until the button is let go, so the picked button doesn't also fire its action
            _resumeWhenReleased = false;
            _engine.LearningPaused = false;
        }
    }

    // ---------- Mouse ----------
    private readonly ChoiceList _layout = new(), _clicks = new();
    private SwitchRow _swap = null!, _both = null!;

    private void BuildMouse()
    {
        var p = NewPage("Mouse mode", "How the pointer moves and which buttons click while you're in Mouse mode.");
        var c1 = NewCard();
        c1.Controls.Add(M3.Section("What moves the pointer"));
        _layout.SetItems(new[]
        {
            ("Wheel and pedals", "Turn the wheel to move sideways, gas moves down, brake moves up. Most precise."),
            ("D-pad", "The D-pad moves the pointer. It starts slow for small nudges and speeds up while held."),
            ("Hybrid", "The wheel moves sideways and the D-pad moves up and down. Feet stay free."),
        });
        _layout.SelectedChanged += (_, _) => { if (!_loading) { _s.PointerLayout = Settings.PointerLayouts[Math.Max(0, _layout.SelectedIndex)].id; Save(); } };
        c1.Controls.Add(_layout);
        p.Controls.Add(c1);

        var c2 = NewCard();
        c2.Controls.Add(M3.Section("Which buttons click"));
        _clicks.SetItems(new[]
        {
            ("Paddles", "Right paddle = left click (hold to drag), left paddle = right click. A and B stay Enter and Esc."),
            ("A and B", "A = left click, B = right click. The paddles become Enter (right) and Esc (left)."),
            ("B and A", "B = left click, A = right click. The paddles become Enter (right) and Esc (left)."),
        });
        _clicks.SelectedChanged += (_, _) =>
        {
            if (_loading) return;
            _s.ApplyClickLayout(Settings.ClickLayouts[Math.Max(0, _clicks.SelectedIndex)].id);
            Save(); _wheel.Invalidate(); BuildEditor();
        };
        c2.Controls.Add(_clicks);
        p.Controls.Add(c2);

        var c3 = NewCard();
        c3.Controls.Add(M3.Section("Pedals"));
        _swap = Switch("Swap the pedals", "Gas moves the pointer up and brake moves it down.", v => _s.SwapPedals = v);
        _both = Switch("Press both pedals to find the pointer", "Jumps the pointer to the centre of the screen and flashes it.", v => _s.BothPedalsCentre = v);
        c3.Controls.Add(_swap); c3.Controls.Add(_both);
        p.Controls.Add(c3);

        var c4 = NewCard();
        c4.Controls.Add(M3.Section("Speed and feel"));
        c4.Controls.Add(M3.Hint("Steering, each pedal, D-pad speed, repeat rate and scrolling are tuned live in the testpad, with a target test that suggests settings for you."));
        var tune = new PillButton { Text = "Open tuning testpad", Style = PillButton.Kind.Filled, Glyph = "", AutoSize = true };
        tune.Click += (_, _) => _openTestpad();
        c4.Controls.Add(tune);
        p.Controls.Add(c4);
    }

    // ---------- Console ----------
    private readonly ChoiceList _paddles = new();

    private void BuildConsole()
    {
        var p = NewPage("Console mode", "No pointer: the D-pad jumps between buttons, links and fields like a game menu.");
        var c1 = NewCard();
        c1.Controls.Add(M3.Section("Controls"));
        foreach (var line in new[]
                 {
                     "D-pad  ·  move the highlight to the next item",
                     "A  ·  select it. On a text box, A opens the keyboard",
                     "B  ·  back (Esc)",
                     "Wheel and pedals  ·  scroll",
                     "START  ·  back to Mouse mode",
                 })
            c1.Controls.Add(new Label { Text = line, AutoSize = true, Font = M3.Body, ForeColor = Theme.Muted, Margin = new Padding(0, 2, 0, 4) });
        p.Controls.Add(c1);

        var c2 = NewCard();
        c2.Controls.Add(M3.Section("Paddles"));
        _paddles.SetItems(new[]
        {
            ("Switch apps", "Jump straight to the previous or next open app, without Alt+Tab or Task view."),
            ("Switch tabs", "Previous or next tab in your browser and other tabbed apps."),
        });
        _paddles.SelectedChanged += (_, _) => { if (!_loading) SetPaddles(_paddles.SelectedIndex == 0); };
        c2.Controls.Add(_paddles);
        p.Controls.Add(c2);

        var c3 = NewCard();
        c3.Controls.Add(M3.Section("Firefox"));
        c3.Controls.Add(M3.Hint("Firefox keeps its page elements private unless accessibility is on. This turns it on in every Firefox profile. Restart Firefox afterwards."));
        var ff = new PillButton { Text = "Fix Firefox for Console mode", Glyph = "", AutoSize = true };
        ff.Click += (_, _) =>
        {
            int n = FirefoxFix.Apply();
            MessageBox.Show(this, n == 0 ? "No Firefox profile was found." :
                $"Turned on accessibility in {n} Firefox profile(s). Close and reopen Firefox for it to take effect.", "WheelDesk");
        };
        c3.Controls.Add(ff);
        p.Controls.Add(c3);
    }

    /// <summary>Moves the console-mode paddle bindings between app switching and tab switching.</summary>
    private void SetPaddles(bool apps)
    {
        foreach (var (tab, app) in new[] { ("ConPrevTab", "ConPrevApp"), ("ConNextTab", "ConNextApp") })
        {
            var from = _s.Get(apps ? tab : app);
            var to = _s.Get(apps ? app : tab);
            if (from.Input != null) { to.Input = from.Input; from.Input = null; }
        }
        Save(); _wheel.Invalidate(); BuildEditor();
    }

    // ---------- Keyboard ----------
    private SwitchRow _autoKb = null!, _kbStart = null!, _kbNav = null!, _kbPedals = null!;

    private void BuildKeyboard()
    {
        var p = NewPage("Keyboard", "The on-screen keyboard never steals focus, so you type straight into the app behind it.");
        var c1 = NewCard();
        _autoKb = Switch("Open the keyboard by itself", "Mouse mode: when you click into a text box. Console mode: when A selects one.", v => _s.AutoKeyboard = v);
        _kbStart = Switch("Also in Start and Windows search", "Off: they open quietly, press HOME when you want to type.", v => _s.KeyboardInStartSearch = v);
        _kbNav = Switch("D-pad moves the key highlight", "While the keyboard is open, the D-pad picks keys instead of moving the pointer.", v => _s.OskControllerNav = v);
        _kbPedals = Switch("Pedals type while the keyboard is open", "Gas types a space, brake deletes. Hold for more.", v => _s.PedalsTypeInKeyboard = v);
        c1.Controls.Add(_autoKb); c1.Controls.Add(_kbStart); c1.Controls.Add(_kbNav); c1.Controls.Add(_kbPedals);
        p.Controls.Add(c1);

        var c2 = NewCard();
        c2.Controls.Add(M3.Section("While it's open"));
        foreach (var line in new[] { "R  ·  type the highlighted key", "A  ·  Enter and close", "B  ·  leave the text box and close", "X  ·  backspace", "Y  ·  space", "HOME  ·  show or hide it any time" })
            c2.Controls.Add(new Label { Text = line, AutoSize = true, Font = M3.Body, ForeColor = Theme.Muted, Margin = new Padding(0, 2, 0, 4) });
        c2.Controls.Add(M3.Hint("Change these on the Buttons page under “While the keyboard is open”."));
        p.Controls.Add(c2);
    }

    // ---------- General ----------
    private SwitchRow _autostart = null!, _menu = null!, _fs = null!, _adminTask = null!, _verbose = null!;
    private bool? _taskKnown;
    private readonly TextBox _apps = new();

    private void BuildGeneral()
    {
        var p = NewPage("General", "Startup, menus and when WheelDesk steps aside for games.");
        var c1 = NewCard();
        _autostart = new SwitchRow { Text = "Start with Windows", Hint = "Runs quietly in the tray after you sign in." };
        _autostart.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            SetAutostart(_autostart.Checked);
            // one way of starting at sign-in at a time
            if (_autostart.Checked && _adminTask.Checked && Elevation.SetTask(false)) { _taskKnown = false; _loading = true; _adminTask.Checked = false; _loading = false; }
        };
        _menu = Switch("Game-style controls in menus", "In Start, search, Alt+Tab and right-click menus: D-pad moves, A selects, B goes back.", v => _s.MenuMode = v);
        c1.Controls.Add(_autostart); c1.Controls.Add(_menu);
        p.Controls.Add(c1);

        var ca = NewCard();
        ca.Controls.Add(M3.Section("Administrator"));
        ca.Controls.Add(M3.Hint(Elevation.IsElevated
            ? "WheelDesk is running as administrator, so it can control every app, including Task Manager and installers."
            : "Windows doesn't let normal apps control apps that run as administrator (Task Manager, installers, some launchers). WheelDesk pauses itself in front of them. Run it as administrator to control those too."));
        _adminTask = new SwitchRow { Text = "Start as administrator when I sign in", Hint = "Uses a Windows scheduled task, so there's no UAC prompt at every start. You approve it once now, and once after each update." };
        _adminTask.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            bool want = _adminTask.Checked;
            bool ok = Elevation.SetTask(want);
            if (ok) _taskKnown = want;
            if (ok && want && IsAutostart()) { SetAutostart(false); _loading = true; _autostart.Checked = false; _loading = false; }
            if (!ok) { _loading = true; _adminTask.Checked = !want; _loading = false; }
        };
        ca.Controls.Add(_adminTask);
        if (!Elevation.IsElevated)
        {
            var restart = new PillButton { Text = "Restart as administrator now", Glyph = "\uE7EF", AutoSize = true };
            restart.Click += (_, _) => { if (Elevation.RestartElevated()) _exitApp(); };
            ca.Controls.Add(restart);
        }
        p.Controls.Add(ca);

        var c2 = NewCard();
        c2.Controls.Add(M3.Section("Games"));
        _fs = Switch("Pause in full-screen games", "Your wheel goes back to being a wheel while a full-screen game is in front.", v => _s.PauseInFullscreenGames = v);
        c2.Controls.Add(_fs);
        c2.Controls.Add(M3.Hint("Also pause while these apps are in front (exe names separated by ;):"));
        _apps.Multiline = true; _apps.Width = 600; _apps.Height = 64; // 96-DPI units: the form scales them
        _apps.BackColor = Theme.Surface2; _apps.ForeColor = Theme.Text; _apps.BorderStyle = BorderStyle.None;
        _apps.Leave += (_, _) => { _s.PauseForApps = _apps.Text; Save(); };
        c2.Controls.Add(_apps);
        p.Controls.Add(c2);

        var cl = NewCard();
        cl.Controls.Add(M3.Section("Logs"));
        cl.Controls.Add(M3.Hint("If something stops working, export the logs and share the zip. They stay on this PC until you share them: no typed text is recorded, only buttons, pauses and errors."));
        var export = new PillButton { Text = "Export logs to Desktop", Glyph = "\uE896", Style = PillButton.Kind.Filled, AutoSize = true };
        export.Click += (_, _) => TrayApp.Instance?.ExportLogs();
        var open = new PillButton { Text = "Open log folder", Glyph = "\uE838", Style = PillButton.Kind.Outlined, AutoSize = true };
        open.Click += (_, _) => { try { System.IO.Directory.CreateDirectory(Log.Dir); System.Diagnostics.Process.Start(Shell.Explorer, Log.Dir); } catch { } };
        cl.Controls.Add(export); cl.Controls.Add(open);
        _verbose = Switch("Detailed logging", "Also records every button press. Turn on while tracking down a problem, then off again.", v => { _s.VerboseLogging = v; Log.Verbose = v; });
        cl.Controls.Add(_verbose);
        p.Controls.Add(cl);

        var c3 = NewCard();
        c3.Controls.Add(M3.Section("Reset"));
        c3.Controls.Add(M3.Hint("Go back to the built-in MOZA R3 layout and default speeds."));
        var reset = new PillButton { Text = "Reset to defaults", Style = PillButton.Kind.Outlined, AutoSize = true };
        reset.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Go back to the built-in MOZA R3 layout and default settings?", "WheelDesk", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            _s = Settings.Defaults(); _s.FirstRunDone = true; _replaceSettings(_s); Save(); LoadOptions(); BuildEditor(); _wheel.Invalidate();
        };
        c3.Controls.Add(reset);
        p.Controls.Add(c3);
    }

    // ---------- Devices ----------
    private readonly TextBox _live = new();

    private readonly Card _devCard = NewCard();
    private string _devKeys = "";

    private void BuildDevices()
    {
        var p = NewPage("Devices", "Choose which controllers WheelDesk listens to, and see what Windows reads from them live.");
        _devCard.Controls.Add(M3.Section("Controllers"));
        _devCard.Controls.Add(M3.Hint("Only MOZA devices are used by default, so gamepads and other joysticks keep working normally in games."));
        p.Controls.Add(_devCard);
        var c = NewCard();
        c.Controls.Add(M3.Section("Live input"));
        _live.Multiline = true; _live.ReadOnly = true; _live.BorderStyle = BorderStyle.None; _live.ScrollBars = ScrollBars.None;
        _live.Font = new Font("Cascadia Mono", 9.5f); _live.BackColor = Theme.Surface; _live.ForeColor = Theme.Muted;
        _live.Width = 700; _live.Height = 420;
        c.Controls.Add(_live);
        p.Controls.Add(c);
    }

    // ---------- load / save ----------
    private void LoadOptions()
    {
        _loading = true;
        _mode.SelectedIndex = _s.IsConsole ? 1 : 0;
        UpdateModeHint();
        _layout.SelectedIndex = Math.Max(0, Array.FindIndex(Settings.PointerLayouts, l => l.id == _s.PointerLayout));
        _clicks.SelectedIndex = Math.Max(0, Array.FindIndex(Settings.ClickLayouts, l => l.id == _s.ClickButtons));
        _swap.Checked = _s.SwapPedals;
        _both.Checked = _s.BothPedalsCentre;
        _paddles.SelectedIndex = _s.Get("ConPrevTab").Input != null && _s.Get("ConPrevApp").Input == null ? 1 : 0;
        _autoKb.Checked = _s.AutoKeyboard;
        _kbStart.Checked = _s.KeyboardInStartSearch;
        _kbPedals.Checked = _s.PedalsTypeInKeyboard;
        _kbNav.Checked = _s.OskControllerNav;
        _autostart.Checked = IsAutostart();
        _taskKnown ??= Elevation.TaskInstalled();
        _adminTask.Checked = _taskKnown.Value;
        _menu.Checked = _s.MenuMode;
        _fs.Checked = _s.PauseInFullscreenGames;
        _verbose.Checked = _s.VerboseLogging;
        _apps.Text = _s.PauseForApps;
        _loading = false;
        UpdateStatus();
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
        if (on) k.SetValue("WheelDesk", $"\"{Elevation.UserCopy}\" --tray");
        else k.DeleteValue("WheelDesk", false);
    }

    private void Save()
    {
        try { _s.Save(); }
        catch (Exception ex) { _statusSub.Text = "Could not save settings: " + ex.Message; }
    }

    private void OnTimer()
    {
        _tick++;
        if (_listening || _resumeWhenReleased) Listen();
        if (_rail.SelectedIndex == 0 && _tick % 12 == 0) UpdateStatus();
        if (_rail.SelectedIndex == 6 && _tick % 4 == 0) { UpdateLive(); UpdateDeviceList(); }
    }

    /// <summary>One switch per connected controller; rebuilt only when the set of controllers changes.</summary>
    private void UpdateDeviceList()
    {
        var all = _hid.Snapshot(allDevices: true).GroupBy(d => d.Key).Select(g => g.First()).OrderBy(d => !Settings.IsMoza(d.Key)).ThenBy(d => d.Name).ToList();
        string keys = string.Join("|", all.Select(d => d.Key));
        if (keys == _devKeys) return;
        _devKeys = keys;
        _devCard.SuspendLayout();
        foreach (var old in _devCard.Controls.OfType<SwitchRow>().ToList()) { _devCard.Controls.Remove(old); old.Dispose(); }
        foreach (var l in _devCard.Controls.OfType<Label>().Where(l => l.Tag as string == "none").ToList()) { _devCard.Controls.Remove(l); l.Dispose(); }
        if (all.Count == 0)
        {
            var none = M3.Hint("No controller has sent anything yet. Move the wheel or press a button.");
            none.Tag = "none"; _devCard.Controls.Add(none);
        }
        foreach (var d in all)
        {
            string key = d.Key;
            bool moza = Settings.IsMoza(key);
            var row = new SwitchRow
            {
                Text = (d.Name.Length > 0 ? d.Name : "Controller") + (moza ? "  ·  MOZA" : ""),
                Hint = $"USB id {key}" + (moza ? " · used by default" : " · ignored by default"),
                Checked = _s.Accepts(key)
            };
            row.CheckedChanged += (_, _) =>
            {
                // replace the lists instead of editing them: the input threads read them
                var allowed = _s.AllowedDevices.Where(k => !k.Equals(key, StringComparison.OrdinalIgnoreCase)).ToList();
                var blocked = _s.BlockedDevices.Where(k => !k.Equals(key, StringComparison.OrdinalIgnoreCase)).ToList();
                if (row.Checked && !moza) allowed.Add(key);
                if (!row.Checked && moza) blocked.Add(key);
                _s.AllowedDevices = allowed; _s.BlockedDevices = blocked;
                Save(); _hid.Invalidate();
            };
            _devCard.Controls.Add(row);
        }
        _devCard.ResumeLayout(true);
        Responsive();
    }

    private void UpdateLive()
    {
        var sb = new StringBuilder();
        var devs = _hid.Snapshot(allDevices: true);
        if (devs.Count == 0)
            sb.AppendLine("No game controller has sent input yet.\r\nMove the wheel or press a button.\r\n\r\nIf nothing shows up: make sure the R3 is in PC mode\r\n(hold S1 + S2) and connected by USB.");
        foreach (var d in devs.OrderBy(d => d.Name))
        {
            sb.AppendLine($"■ {d.Name}  [{d.Key}]{(_s.Accepts(d.Key) ? "" : "  (ignored)")}");
            foreach (var kv in d.Axes.OrderBy(k => k.Key))
            {
                int bars = (int)Math.Round(kv.Value * 24);
                string label = d.AxisNames.TryGetValue(kv.Key, out var n) ? n : kv.Key;
                sb.AppendLine($"  {label,-12} {new string('█', bars)}{new string('·', 24 - bars)} {kv.Value:0.000}");
            }
            var pressed = d.Pressed.Select(p => MozaR3Preset.NameOf(p) + (MozaR3Preset.Names.ContainsKey(p) ? $" ({HidInput.ControlLabel(p)})" : "")).ToList();
            sb.AppendLine("  Pressed: " + (pressed.Count == 0 ? "–" : string.Join(", ", pressed)));
            sb.AppendLine();
        }
        sb.AppendLine(_engine.Paused
            ? "Status: paused" + (_engine.LearningPaused ? " (picking a button)" : _engine.AutoPaused ? $" ({_engine.AutoPauseReason})" : "")
            : "Status: active");
        if (_live.Text != sb.ToString()) _live.Text = sb.ToString();
    }
}
