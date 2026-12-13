namespace WheelDesk;

/// <summary>
/// Built-in layout for the MOZA R3 wheel (A/B/X/Y, N, WIP, FL, PL, BOX, P, CAM, R, RADIO, START, S1, S2,
/// HOME, MENU, D-pad and two paddles) with the pedals plugged into the base.
/// Button numbers are the ones Windows reports for this wheel (from published R3 presets):
/// 1 A, 2 B, 3 Y, 4 X (MOZA's official R3 button diagram), 13 left paddle, 14 right paddle, 19 N, 20 WIP, 21 FL, 22 CAM, 23 RADIO,
/// 24 S1, 25 HOME, 32 P, 33 BOX, 34 PL, 35 R, 36 START, 37 S2, 38 MENU. D-pad = hat switch.
/// Axes: X steering, Z gas, Rz brake, Slider clutch.
/// </summary>
public static class MozaR3Preset
{
    public static InputRef Btn(int n, string name) => new() { Control = $"B9.{n}", DeviceName = name };

    /// <summary>Names printed on the R3 wheel for each control id.</summary>
    public static readonly System.Collections.Generic.Dictionary<string, string> Names = new()
    {
        ["B9.1"] = "A", ["B9.2"] = "B", ["B9.3"] = "Y", ["B9.4"] = "X",
        ["B9.5"] = "D-pad up", ["B9.6"] = "D-pad right", ["B9.7"] = "D-pad down", ["B9.8"] = "D-pad left",
        ["H1.39.0.U"] = "D-pad up", ["H1.39.0.R"] = "D-pad right", ["H1.39.0.D"] = "D-pad down", ["H1.39.0.L"] = "D-pad left",
        ["B9.13"] = "Left paddle", ["B9.14"] = "Right paddle",
        ["B9.19"] = "N", ["B9.20"] = "WIP", ["B9.21"] = "FL", ["B9.22"] = "CAM", ["B9.23"] = "RADIO", ["B9.24"] = "S1", ["B9.25"] = "HOME",
        ["B9.32"] = "P", ["B9.33"] = "BOX", ["B9.34"] = "PL", ["B9.35"] = "R", ["B9.36"] = "START", ["B9.37"] = "S2", ["B9.38"] = "MENU",
    };

    public static string NameOf(string control) => Names.TryGetValue(control, out var n) ? n : HidInput.ControlLabel(control);

    /// <summary>An input for any wheel control id (D-pad directions keep their button fallback).</summary>
    public static InputRef ForControl(string control, string name) =>
        control.StartsWith("H1.39.0.") ? Hat(control[^1..], name) : new InputRef { Control = control, DeviceName = name };

    /// <summary>D-pad: hat switch, with buttons 5-8 (up/right/down/left) as a fallback some firmware reports.</summary>
    public static InputRef Hat(string d, string name) => new()
    {
        Control = $"H1.39.0.{d}", DeviceName = name,
        Alternatives = new() { "B9." + (d switch { "U" => 5, "R" => 6, "D" => 7, _ => 8 }) }
    };

    public static Settings Create()
    {
        var s = new Settings();
        s.EnsureAllActions();

        s.Get("PointerX").Input = new InputRef { Control = "A1.30.0", Rest = 0.5, Full = 1.0, DeviceName = "Steering" };
        // pedals: candidates in order; whichever is pressed first locks in, rest position auto-detected
        s.Get("PointerDown").Input = new InputRef { Control = "A1.32.0", AutoRest = true, DeviceName = "Gas pedal",
            Alternatives = new() { "A2.C4.0", "A1.31.0" } };
        s.Get("PointerUp").Input = new InputRef { Control = "A1.35.0", AutoRest = true, DeviceName = "Brake pedal",
            Alternatives = new() { "A2.C5.0", "A1.33.0", "A1.34.0" } };
        s.Get("ScrollDownAxis").Input = new InputRef { Control = "A1.36.0", AutoRest = true, DeviceName = "Clutch pedal (if fitted)",
            Alternatives = new() { "A2.C6.0" } };

        // fingers
        s.Get("LeftClick").Input = Btn(14, "Right paddle");
        s.Get("RightClick").Input = Btn(13, "Left paddle");
        // right thumb
        s.Get("Enter").Input = Btn(1, "A");
        s.Get("Escape").Input = Btn(2, "B");
        s.Get("ShowDesktop").Input = Btn(4, "X");
        s.Get("AltTab").Input = Btn(3, "Y");
        s.Get("Start").Input = Btn(33, "BOX");
        s.Get("ModeToggle").Input = Btn(36, "START (tap)");
        s.Get("OpenApp").Input = Btn(36, "START (hold 1.5 s)");
        s.Get("TaskView").Input = Btn(32, "P");
        s.Get("ConPrevApp").Input = Btn(13, "Left paddle (console)");
        s.Get("ConNextApp").Input = Btn(14, "Right paddle (console)");
        s.Get("LayerVertical").Input = Btn(35, "R (hold)");
        s.Get("Paste").Input = Btn(34, "PL");
        // menus (Start, search, Alt+Tab): A selects, B goes back, even when A/B are set to click
        s.Get("MenuSelect").Input = Btn(1, "A (in menus)");
        s.Get("NavSelect").Input = Btn(1, "A (console)");
        s.Get("NavBack").Input = Btn(2, "B (console)");
        s.Get("MenuBack").Input = Btn(2, "B (in menus)");
        // keyboard open: Xbox-style controls
        s.Get("OskEnter").Input = Btn(1, "A (keyboard open)");
        s.Get("OskExit").Input = Btn(2, "B (keyboard open)");
        s.Get("OskSuggestUp").Input = Btn(13, "Left paddle (keyboard open)");
        s.Get("OskSuggestDown").Input = Btn(14, "Right paddle (keyboard open)");
        s.Get("OskBackspace").Input = Btn(4, "X (keyboard open)");
        s.Get("OskSpace").Input = Btn(3, "Y (keyboard open)");
        s.Get("OskPress").Input = Btn(35, "R (keyboard open)");
        // left thumb
        s.Get("Up").Input = Hat("U", "D-pad up");
        s.Get("Down").Input = Hat("D", "D-pad down");
        s.Get("Left").Input = Hat("L", "D-pad left");
        s.Get("Right").Input = Hat("R", "D-pad right");
        s.Get("LayerScroll").Input = Btn(22, "CAM (hold)");
        s.Get("VoiceTyping").Input = Btn(23, "RADIO");
        s.Get("BrowserBack").Input = Btn(19, "N");
        s.Get("BrowserForward").Input = Btn(20, "WIP");
        s.Get("Copy").Input = Btn(21, "FL");
        // centre
        s.Get("KeyboardToggle").Input = Btn(25, "HOME");
        s.Get("QuickSettings").Input = Btn(38, "MENU (tap)");
        s.Get("MappingToggle").Input = Btn(38, "MENU (hold 1.5 s)");
        s.Get("VolumeDown").Input = Btn(24, "S1");
        s.Get("VolumeUp").Input = Btn(37, "S2");
        return s;
    }

    /// <summary>Rewrites the click / Enter / Esc bindings for the chosen click layout.</summary>
    public static void ApplyClickLayout(Settings s, string id)
    {
        s.ClickButtons = id;
        InputRef a = Btn(1, "A"), b = Btn(2, "B"), rp = Btn(14, "Right paddle"), lp = Btn(13, "Left paddle");
        (InputRef left, InputRef right, InputRef enter, InputRef esc) = id switch
        {
            "AB" => (a, b, rp, lp),
            "BA" => (b, a, rp, lp),
            _ => (rp, lp, a, b),
        };
        s.Get("LeftClick").Input = left;
        s.Get("RightClick").Input = right;
        s.Get("Enter").Input = enter;
        s.Get("Escape").Input = esc;
    }
}
