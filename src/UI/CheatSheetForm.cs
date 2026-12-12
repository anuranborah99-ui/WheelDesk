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
        MaximizeBox = false;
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
        // the wheel picture covers every button; the table below only lists the wheel, pedals and other axes
        Row("Wheel and pedals", "What they do", header: true);
        var groups = s.Bindings.Where(b => b.Input != null && !string.IsNullOrEmpty(b.Input.Control) && b.Input.Control.StartsWith("A"))
            .GroupBy(b => b.Input!.AutoRest ? "auto:" + b.Action : b.Input!.Device + "|" + b.Input!.Control);
        foreach (var g in groups)
        {
            var first = g.First();
            string name = first.Input!.DeviceName.Length > 0 && first.Input.Device == "*"
                ? first.Input.DeviceName.Split(" (")[0]
                : first.Input.Describe();
            Row(name, string.Join("  ·  ", g.Select(b => Labels(b, s))));
        }
        if (s.BothPedalsCentre && s.PedalsMovePointer) Row("Gas + brake together", "Centre the pointer and flash it (find it fast)");
        var hint = new Label
        {
            AutoSize = true, MaximumSize = new Size(640, 0), ForeColor = Theme.Muted, Margin = new Padding(0, 14, 0, 10),
            Text = "Pedals are detected automatically the first time you press them (swap them in Settings or the testpad). " +
                   "If a button does the wrong thing on your wheel, open Settings and click Learn on that row."
        };
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, FlowDirection = FlowDirection.LeftToRight };
        var ok = new PillButton { Text = "Got it", Width = 120, Tag = "primary" };
        ok.Click += (_, _) => Close();
        var settings = new PillButton { Text = "Settings…", Width = 130 };
        settings.Click += (_, _) => { Close(); openSettings(); };
        var tune = new PillButton { Text = "Tune in the testpad…", Width = 190 };
        tune.Click += (_, _) => { Close(); openTestpad(); };
        buttons.Controls.Add(ok); buttons.Controls.Add(tune); buttons.Controls.Add(settings);

        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true };
        var title = new Label { Text = "Your controls", AutoSize = true, Font = Theme.Title, ForeColor = Theme.Text, Margin = new Padding(0, 8, 0, 10) };
        var wheel = new WheelDiagram { Margin = new Padding(0, 0, 0, 8), Describe = key => Describe(key, s) };
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        // sizes here are in 96-DPI units; the form scales them to the monitor
        float k = Theme.FactorAt(Cursor.Position);
        int ww = Math.Min(1180, (int)(wa.Width * 0.92 / k));
        ww = Math.Min(ww, (int)((wa.Height * 0.62 / k) * WheelDiagram.DW / WheelDiagram.DH));
        wheel.FitWidth(ww);
        stack.Controls.Add(title); stack.Controls.Add(wheel); stack.Controls.Add(table); stack.Controls.Add(hint); stack.Controls.Add(buttons);
        Controls.Add(stack);
        AcceptButton = ok;
        Theme.Apply(this);
        Theme.EndForm(this);
    }

    /// <summary>Text lines for one callout on the wheel picture.</summary>
    public static string[] Describe(string key, Settings s)
    {
        string For(string control)
        {
            var list = s.Bindings.Where(b => b.Input != null && b.Input.Device == "*" &&
                                             (b.Input.Control == control || (b.Input.Alternatives?.Contains(control) ?? false)))
                .OrderBy(b => b.Input!.DeviceName.Contains('(') ? 1 : 0)
                .Select(b => Labels(b, s)).Distinct().ToList();
            return list.Count == 0 ? "(not used)" : string.Join("  ·  ", list);
        }
        if (key == "abxy")
            return new[] { "A  " + For("B9.1"), "B  " + For("B9.2"), "X  " + For("B9.4"), "Y  " + For("B9.3") };
        if (key == "dpad")
        {
            bool ptr = s.DpadHorizontal || s.DpadVertical;
            return new[]
            {
                s.IsConsole ? "Jump to the next item (console mode)" : ptr ? "Move the pointer (hold = faster)" : "Arrow keys",
                "Menus, Alt+Tab and keyboard: move the highlight"
            };
        }
        return new[] { For(key) };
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
