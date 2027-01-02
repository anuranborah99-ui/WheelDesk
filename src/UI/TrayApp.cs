using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace WheelDesk;

public sealed class TrayApp : ApplicationContext
{
    private readonly HidInput _hid;
    private readonly Engine _engine;
    private Settings _settings;
    private readonly NotifyIcon _tray;
    private readonly OskForm _osk;
    private SettingsForm? _settingsForm;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly Icon _iconOn, _iconOff;
    private readonly PointerFlash _flash;
    private readonly FocusWatcher _focus;
    private readonly Navigator _nav;
    private readonly NavHighlight _highlight;
    private readonly Toast _toast;
    private readonly Watchdog _watchdog;
    public static TrayApp? Instance { get; private set; }

    private void ToggleMode()
    {
        _settings.NavMode = _settings.IsConsole ? "Mouse" : "Console";
        try { _settings.Save(); } catch { }
        if (_settings.IsConsole)
        {
            _toast.Pop("Console mode", "D-pad: move  ·  A: select  ·  B: back  ·  wheel: scroll  ·  paddles: switch app  ·  START: mouse mode");
            _nav.Begin();
        }
        else
        {
            _nav.Hide();
            string how = Settings.PointerLayouts.FirstOrDefault(l => l.id == _settings.PointerLayout).label ?? "";
            _toast.Pop("Mouse mode", how + "  ·  START: console mode");
        }
        UpdateTray();
    }
    private bool _oskAuto, _adminNoticeShown;

    /// <summary>Text box focused: open the keyboard. Focus moved elsewhere: close it again if it opened by itself.</summary>
    private void OnTextFocus(bool text, string exe)
    {
        if (!_settings.AutoKeyboard || _engine.Paused) return;
        // Opening is always your choice: a click on a text box (Mouse mode) or A on one (Console mode).
        // Apps that put the cursor in a box by themselves (browser start pages, chat apps) don't open it.
        if (text)
        {
            if (_settings.KeyboardInStartSearch && !_settings.IsConsole && Foreground.IsStartOrSearch(exe)) OpenForText();
            return;
        }
        if (_oskAuto && _osk.Visible) { _osk.Hide(); _oskAuto = false; }
    }

    /// <summary>Opens the keyboard because the user deliberately picked a text box (A in console mode, or a click).</summary>
    private void OpenForText()
    {
        if (!_settings.AutoKeyboard || _engine.Paused) return;
        if (!_osk.Visible) { Log.Info($"Keyboard opened for a text box ({Foreground.ForegroundExe()})"); _osk.PlaceOnScreen(); _osk.Show(); _oskAuto = true; }
    }

    public TrayApp(bool startHidden)
    {
        Instance = this;
        _settings = Settings.Load();
        Log.Verbose = _settings.VerboseLogging;
        Log.Info($"WheelDesk {Application.ProductVersion} starting on {Environment.OSVersion.VersionString}, administrator {Foreground.SelfElevated}, " +
                 $"mode {_settings.NavMode}, layout {_settings.PointerLayout}, settings v{_settings.Version}");
        _osk = new OskForm(); // first control: installs the WinForms sync context
        _hid = new HidInput { Filter = key => _settings.Accepts(key) };
        _engine = new Engine(_hid, _settings, SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext());
        _osk.VisibleChanged += (_, _) => _engine.OskVisible = _osk.Visible;

        _iconOn = MakeIcon();
        _iconOff = MakeIcon(paused: true);

        _pauseItem = new ToolStripMenuItem("Pause", null, (_, _) => { _engine.UserPaused = !_engine.UserPaused; UpdateTray(); });
        var menu = new ContextMenuStrip { Renderer = Theme.MenuRenderer, ForeColor = Theme.Text, BackColor = Theme.Surface, Font = Theme.Body, ShowImageMargin = false };
        menu.Items.Add("Open WheelDesk", null, (_, _) => ToggleApp());
        menu.Items.Add("Controls cheat sheet", null, (_, _) => ShowCheatSheet());
        menu.Items.Add("Tuning testpad…", null, (_, _) => ShowTestpad());
        menu.Items.Add("Settings…", null, (_, _) => ShowSettings());
        menu.Items.Add("Show / hide keyboard", null, (_, _) => ToggleKeyboard());
        menu.Items.Add("Switch Console / Mouse mode", null, (_, _) => ToggleMode());
        menu.Items.Add(_pauseItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Export logs to Desktop…", null, (_, _) => ExportLogs());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Icon = _iconOn, Visible = true, Text = "WheelDesk", ContextMenuStrip = menu };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ToggleApp(); }; // the tray icon opens the main window

        _engine.ToggleKeyboard += ToggleKeyboard;
        _engine.OpenTestpad += ShowTestpad;
        _engine.OpenApp += ToggleApp;
        _engine.HideKeyboard += () => { _osk.Hide(); _oskAuto = false; };
        var ui = SynchronizationContext.Current!;
        _focus = new FocusWatcher((text, exe) => ui.Post(_ => OnTextFocus(text, exe), null));
        _focus.Start();
        _highlight = new NavHighlight();
        _nav = new Navigator(ui) { Allowed = () => _settings.IsConsole };
        _nav.HighlightChanged += r => _highlight.ShowAt(r);
        _engine.Nav = _nav;
        _nav.Selected += () => _focus.CheckSoon(() => ui.Post(_ => OpenForText(), null));
        _engine.Clicked += () =>
        {
            // a click into a text box that already had focus fires no focus event; Start/search stays quiet
            if (!_settings.KeyboardInStartSearch && Foreground.IsStartOrSearch(Foreground.ForegroundExe())) return;
            _focus.CheckSoon(() => ui.Post(_ => OpenForText(), null));
        };
        _toast = new Toast();
        _engine.ModeChanged += ToggleMode;
        _engine.AppSwitched += title => _toast.Pop(title.Length > 60 ? title[..57] + "…" : title, "Paddles: previous / next app", 900);
        _nav.FellBackToTab += exe =>
        {
            bool ff = exe.Equals("firefox.exe", StringComparison.OrdinalIgnoreCase);
            _toast.Pop("Tab navigation", ff ? "Firefox isn't sharing page elements. Settings › Fix Firefox, then restart Firefox."
                                            : "This app doesn't share its elements, so the D-pad moves with Tab / Shift+Tab.", ff ? 3500 : 2200);
        };
        _osk.VisibleChanged += (_, _) => { if (_osk.Visible) _nav.Hide(); };
        _flash = new PointerFlash();
        _engine.FlashPointer += p => _flash.FlashAt(p);
        _engine.OskNavigate += (dx, dy) => _osk.Navigate(dx, dy);
        _engine.OskPress += () => _osk.PressHighlighted();
        _engine.PauseStateChanged += UpdateTray;
        _engine.PauseStateChanged += () =>
        {
            bool admin = _engine.AutoPaused && _engine.AutoPauseReason == Engine.AdminReason && !_engine.NoDevice;
            if (admin && !_adminNoticeShown)
                _toast.Pop("Paused: this app runs as administrator", "Windows doesn't let normal apps control it. Switch away and WheelDesk carries on, or turn on Settings › General › Run as administrator.", 3200);
            _adminNoticeShown = admin;
        };
        _engine.UserPauseToggled += () =>
            _toast.Pop(_engine.UserPaused ? "WheelDesk paused" : "WheelDesk resumed",
                       _engine.UserPaused ? "Hold MENU for 1.5 s to resume." : "Your wheel controls the PC again.", 2200);
        bool gameNotice = false;
        _engine.PauseStateChanged += () =>
        {
            bool game = _engine.AutoPaused && _engine.AutoPauseReason != Engine.AdminReason && !_engine.NoDevice;
            if (game && !gameNotice)
                _toast.Pop("Paused for " + _engine.AutoPauseReason, "WheelDesk carries on when you leave it. Turn this off in Settings › General › Games.", 2600);
            gameNotice = game;
        };
        _engine.Start();
        // a newer copy started: it signals this event and we step aside
        var exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ExitEventName);
        new Thread(() =>
        {
            exitEvent.WaitOne();
            Log.Info("A newer WheelDesk started: closing this one");
            ui.Post(_ => ExitThread(), null);
        }) { IsBackground = true, Name = "WheelDesk exit listener" }.Start();
        _watchdog = new Watchdog(_hid, _engine, _nav, ui, () => _settings);
        _watchdog.Recovered += text => _toast.Pop("Fixed itself", text + " Details are in the log.", 2600);
        TrimSoon(8000);
        UpdateTray();

        // WheelDesk only turns on with the R3: give the wheel a moment to report in, then greet accordingly
        var startCheck = new System.Windows.Forms.Timer { Interval = 1500 };
        startCheck.Tick += (_, _) =>
        {
            startCheck.Stop(); startCheck.Dispose();
            _started = true;
            if (Elevation.IsSafeCopy && Elevation.UpdateWaiting(out string next))
            {
                _tray.ShowBalloonTip(6000, $"WheelDesk {next} is ready", "Open WheelDesk from the Start menu to finish the update. Windows asks for permission once.", ToolTipIcon.Info);
                return;
            }
            if (_engine.NoDevice)
            {
                if (!startHidden)
                    _tray.ShowBalloonTip(3500, "Waiting for your MOZA R3", "WheelDesk turns on when the R3 is connected in PC mode (hold S1 + S2 to switch).", ToolTipIcon.Info);
                return;
            }
            if (!_settings.FirstRunDone)
            {
                _settings.FirstRunDone = true;
                try { _settings.Save(); } catch { }
                ShowCheatSheet();
            }
            else if (!startHidden) ShowCheatSheet();
            else _tray.ShowBalloonTip(2500, "WheelDesk is running", "Your wheel now controls the mouse. Right-click the tray icon for options.", ToolTipIcon.Info);
        };
        startCheck.Start();
        _engine.DeviceConnected += on =>
        {
            if (!on) { _osk.Hide(); _oskAuto = false; _nav.Hide(); }
            if (!_started) return; // the start-up greeting covers the first connection
            _toast.Pop(on ? "MOZA R3 connected" : "MOZA R3 disconnected",
                       on ? "WheelDesk is on." : "WheelDesk is idle until the R3 is back.", 2200);
        };
    }
    private bool _started;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

    /// <summary>
    /// Once the windows are closed WheelDesk only sits in the tray: release the memory the UI used
    /// (startup code, window bitmaps) so the idle footprint stays small.
    /// </summary>
    private static void TrimSoon(int ms = 1500)
    {
        var t = new System.Windows.Forms.Timer { Interval = ms };
        t.Tick += (_, _) =>
        {
            t.Stop(); t.Dispose();
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            // no working-set trim: paging the input code out made the first press after a pause slow
        };
        t.Start();
    }

    /// <summary>Zips logs, settings and a diagnostic report onto the Desktop and shows it in Explorer.</summary>
    public void ExportLogs()
    {
        try
        {
            string zip = Log.Export(_watchdog.Report());
            System.Diagnostics.Process.Start(Shell.Explorer, $"/select,\"{zip}\"");
            _toast.Pop("Logs saved to your Desktop", System.IO.Path.GetFileName(zip) + "  ·  share this file", 3200);
        }
        catch (Exception ex)
        {
            Log.Error("Export failed", ex);
            MessageBox.Show("Couldn't save the logs: " + ex.Message + "\n\nThey are in " + Log.Dir, "WheelDesk");
        }
    }

    private void ToggleKeyboard()
    {
        _oskAuto = false;
        if (_osk.Visible) _osk.Hide();
        else { Log.Info("Keyboard opened by the keyboard button"); _osk.PlaceOnScreen(); _osk.Show(); }
    }

    private TestpadForm? _testpad;
    private void ShowTestpad()
    {
        if (_testpad is { IsDisposed: false }) { _testpad.Activate(); return; }
        _testpad = new TestpadForm(_engine, () => _settings);
        _testpad.FormClosed += (_, _) => TrimSoon();
        _testpad.Show();
        _testpad.Activate();
    }

    private CheatSheetForm? _sheet;
    private void ShowCheatSheet()
    {
        if (_sheet is { IsDisposed: false }) { _sheet.Activate(); return; }
        _sheet = new CheatSheetForm(_settings, ShowSettings, ShowTestpad);
        _sheet.FormClosed += (_, _) => TrimSoon();
        _sheet.Show();
        _sheet.Activate();
    }

    /// <summary>Hold START: open WheelDesk in front, or close it if it's already in front.</summary>
    private void ToggleApp()
    {
        if (_settingsForm is { IsDisposed: false, Visible: true } && Native.GetForegroundWindow() == _settingsForm.Handle)
        {
            _settingsForm.Close();
            return;
        }
        ShowSettings();
        if (_settingsForm != null)
        {
            _settingsForm.ShowHome();
            if (_settingsForm.WindowState == FormWindowState.Minimized) _settingsForm.WindowState = FormWindowState.Normal;
            AppSwitcher.Activate(_settingsForm.Handle); // Windows doesn't let a background app take the front without this
        }
    }

    private void ShowSettings()
    {
        if (_settingsForm is { IsDisposed: false }) { _settingsForm.Activate(); return; }
        _settingsForm = new SettingsForm(_hid, _engine, _settings, s => { _settings = s; _engine.Apply(s); }, ShowTestpad, ShowCheatSheet, ExitThread);
        _settingsForm.FormClosed += (_, _) => TrimSoon();
        _settingsForm.Show();
        _settingsForm.Activate();
    }

    private void UpdateTray()
    {
        bool p = _engine.Paused && !_engine.LearningPaused;
        _tray.Icon = p ? _iconOff : _iconOn;
        string why = _engine.NoDevice ? "waiting for the R3" : _engine.UserPaused ? "paused" : _engine.AutoPaused ? $"paused for {_engine.AutoPauseReason}" : "active";
        string text = $"WheelDesk – {(_settings.IsConsole ? "console" : "mouse")} mode, {why}";
        _tray.Text = text.Length > 63 ? text[..63] : text;
        _pauseItem.Text = _engine.UserPaused ? "Resume" : "Pause";
    }

    protected override void ExitThreadCore()
    {
        Log.Info("WheelDesk exiting");
        _watchdog.Dispose();
        _focus.Dispose();
        _nav.Dispose();
        _engine.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _osk.Close();
        _hid.Dispose();
        Log.Flush(800);
        base.ExitThreadCore();
    }

    /// <summary>Draws a small steering-wheel icon so the exe needs no image files.</summary>
    public static Icon MakeIcon(bool paused = false)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var col = paused ? Color.FromArgb(150, 150, 150) : Color.FromArgb(0, 150, 255);
            using var pen = new Pen(col, 4);
            g.DrawEllipse(pen, 3, 3, 26, 26);
            using var b = new SolidBrush(col);
            g.FillEllipse(b, 12, 12, 8, 8);
            using var spoke = new Pen(col, 3.5f);
            g.DrawLine(spoke, 4, 15, 13, 16);
            g.DrawLine(spoke, 28, 15, 19, 16);
            g.DrawLine(spoke, 16, 20, 16, 28);
            if (paused)
            {
                using var p = new Pen(Color.FromArgb(220, 60, 60), 3.5f);
                g.DrawLine(p, 6, 26, 26, 6);
            }
        }
        IntPtr h = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(h).Clone();
        Native.DestroyIcon(h);
        return icon;
    }
}
