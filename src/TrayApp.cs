using System;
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

    public TrayApp(bool startHidden)
    {
        _settings = Settings.Load();
        _osk = new OskForm(); // first control: installs the WinForms sync context
        _hid = new HidInput();
        _engine = new Engine(_hid, _settings, SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext());
        _osk.VisibleChanged += (_, _) => _engine.OskVisible = _osk.Visible;

        _iconOn = MakeIcon();
        _iconOff = MakeIcon(paused: true);

        _pauseItem = new ToolStripMenuItem("Pause", null, (_, _) => { _engine.UserPaused = !_engine.UserPaused; UpdateTray(); });
        var menu = new ContextMenuStrip();
        menu.Items.Add("Settings && quick setup…", null, (_, _) => ShowSettings());
        menu.Items.Add("Show / hide keyboard", null, (_, _) => ToggleKeyboard());
        menu.Items.Add(_pauseItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Icon = _iconOn, Visible = true, Text = "WheelDesk", ContextMenuStrip = menu };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };

        _engine.ToggleKeyboard += ToggleKeyboard;
        _engine.OskNavigate += (dx, dy) => _osk.Navigate(dx, dy);
        _engine.OskPress += () => _osk.PressHighlighted();
        _engine.PauseStateChanged += UpdateTray;
        _engine.Start();
        UpdateTray();

        if (!_settings.FirstRunDone || !startHidden) ShowSettings();
        else _tray.ShowBalloonTip(2500, "WheelDesk is running", "Your wheel now controls the mouse. Right-click the tray icon for options.", ToolTipIcon.Info);
    }

    private void ToggleKeyboard()
    {
        if (_osk.Visible) _osk.Hide();
        else { _osk.PlaceOnScreen(); _osk.Show(); }
    }

    private void ShowSettings()
    {
        if (_settingsForm is { IsDisposed: false }) { _settingsForm.Activate(); return; }
        _settingsForm = new SettingsForm(_hid, _engine, _settings, s => { _settings = s; _engine.Apply(s); });
        _settingsForm.Show();
        _settingsForm.Activate();
    }

    private void UpdateTray()
    {
        bool p = _engine.Paused && !_engine.LearningPaused;
        _tray.Icon = p ? _iconOff : _iconOn;
        string why = _engine.UserPaused ? "paused" : _engine.AutoPaused ? $"paused for {_engine.AutoPauseReason}" : "active";
        string text = $"WheelDesk – {why}";
        _tray.Text = text.Length > 63 ? text[..63] : text;
        _pauseItem.Text = _engine.UserPaused ? "Resume" : "Pause";
    }

    protected override void ExitThreadCore()
    {
        _engine.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _osk.Close();
        _hid.Dispose();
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
