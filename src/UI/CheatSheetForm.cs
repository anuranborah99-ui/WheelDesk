using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WheelDesk;

/// <summary>Shows what every wheel control does. Opens on first launch and from the tray menu.</summary>
public sealed class CheatSheetForm : Form
{
    public CheatSheetForm(Settings s, Action openSettings, Action openTestpad)
    {
        Theme.BeginForm(this);
        Text = "WheelDesk – your controls";
        Icon = TrayApp.MakeIcon();

        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        Padding = new Padding(24, 8, 24, 20);

        var table = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, CellBorderStyle = TableLayoutPanelCellBorderStyle.None };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        void Row(string control, string action, bool header = false)
        {
            var bold = new Font("Segoe UI Variable Text", 10f, FontStyle.Bold);
            var reg = new Font("Segoe UI Variable Text", 10f);
            table.Controls.Add(new Label { Text = control, AutoSize = true, Font = bold, ForeColor = header ? Theme.Muted : Color.FromArgb(120, 190, 255), Margin = new Padding(0, 5, 24, 5) });
            table.Controls.Add(new Label { Text = action, AutoSize = true, Font = header ? bold : reg, ForeColor = header ? Theme.Muted : Theme.Text, Margin = new Padding(0, 5, 0, 5) });
        }

        Row("Mode", (s.IsConsole ? "Console mode" : "Mouse mode: " + (Settings.PointerLayouts.FirstOrDefault(l => l.id == s.PointerLayout).label ?? "")) + "   (START switches)", header: true);
        Row("Wheel control", "What it does", header: true);
        // group actions that share one physical control (e.g. A = Enter / type key)
        var groups = s.Bindings.Where(b => b.Input != null && !string.IsNullOrEmpty(b.Input.Control))
            .GroupBy(b => b.Input!.AutoRest ? "auto:" + b.Action : b.Input!.Device + "|" + b.Input!.Control);
        foreach (var g in groups)
        {
            var first = g.First();
            string name = first.Input!.DeviceName.Length > 0 && first.Input.Device == "*"
                ? first.Input.DeviceName.Split(" (")[0]
                : first.Input.Describe();
            string what = string.Join("  ·  ", g.Select(b => Labels(b, s)));
            Row(name, what);
        }

        if (s.BothPedalsCentre && s.PedalsMovePointer) Row("Gas + brake together", "Centre the pointer and flash it (find it fast)");
        var hint = new Label
        {
            AutoSize = true, MaximumSize = new Size(640, 0), ForeColor = Theme.Muted, Margin = new Padding(0, 14, 0, 10),
            Text = "Pedals are detected automatically the first time you press them (swap them in Settings or the testpad). " +
                   "If a button does the wrong thing on your wheel, open Settings and click Learn on that row."
        };
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, FlowDirection = FlowDirection.LeftToRight };
        var ok = new Button { Text = "Got it", Width = 120, Tag = "primary" };
        ok.Click += (_, _) => Close();
        var settings = new Button { Text = "Settings…", Width = 130 };
        settings.Click += (_, _) => { Close(); openSettings(); };
        var tune = new Button { Text = "Tune in the testpad…", Width = 190 };
        tune.Click += (_, _) => { Close(); openTestpad(); };
        buttons.Controls.Add(ok); buttons.Controls.Add(tune); buttons.Controls.Add(settings);

        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true };
        var title = new Label { Text = "Your controls", AutoSize = true, Font = Theme.Title, ForeColor = Theme.Text, Margin = new Padding(0, 8, 0, 10) };
        stack.Controls.Add(title); stack.Controls.Add(table); stack.Controls.Add(hint); stack.Controls.Add(buttons);
        Controls.Add(stack);
        AcceptButton = ok;
        Theme.Apply(this);
        Theme.EndForm(this);
    }

    private static string Labels(Binding b, Settings s)
    {
        string l = Actions.ById[b.Action].Label;
        if ((s.DpadVertical && b.Action is "Up" or "Down") || (s.DpadHorizontal && b.Action is "Left" or "Right"))
            l = $"Move pointer {b.Action.ToLowerInvariant()} (hold = faster)  ·  keyboard: move highlight";
        else if (b.Action is "Up" or "Down" or "Left" or "Right")
            l = $"Arrow {b.Action.ToLowerInvariant()}  ·  console mode: jump to the next item {b.Action.ToLowerInvariant()}";
        string? ctx = b.Input!.DeviceName.Contains('(') ? b.Input.DeviceName[(b.Input.DeviceName.IndexOf('(') + 1)..].TrimEnd(')') : null;
        return ctx != null && !l.Contains(ctx, StringComparison.OrdinalIgnoreCase) ? $"{l} ({ctx})" : l;
    }
}
