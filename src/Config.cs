using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace WheelDesk;

public enum ActionKind { Axis, Button }

/// <summary>A physical input: a control on a device. Device "*" = any connected controller.</summary>
public sealed class InputRef
{
    public string Device { get; set; } = "*";
    public string DeviceName { get; set; } = "";
    public string Control { get; set; } = "";
    // axis calibration (raw 0..1 values captured while learning)
    public double Rest { get; set; } = 0.5;
    public double Full { get; set; } = 1.0;
    /// <summary>Pedal auto mode: other axis ids to try. The first candidate that is actually pressed
    /// gets locked in, and its rest position is detected automatically (no calibration needed).</summary>
    public List<string>? Alternatives { get; set; }
    public bool AutoRest { get; set; }

    public bool SameAs(InputRef? o) => o != null && o.Device == Device && o.Control == Control && !string.IsNullOrEmpty(Control);

    public string Describe() =>
        string.IsNullOrEmpty(Control) ? "" :
        AutoRest ? "Auto-detected pedal" + (DeviceName.Length > 0 ? $" ({DeviceName})" : "") :
        (DeviceName.Length > 0 ? DeviceName : HidInput.ControlLabel(Control)) +
        (Device == "*" ? "" : $" · {HidInput.ControlLabel(Control)}");
}

public sealed class Binding
{
    public string Action { get; set; } = "";
    public InputRef? Input { get; set; }
    public string Keys { get; set; } = ""; // only for Custom actions
}

public sealed class Settings
{
    public int Version { get; set; } = 5;
    public const int CurrentVersion = 5;
    public List<Binding> Bindings { get; set; } = new();

    /// <summary>"Delta": turning the wheel moves the pointer like a big trackball knob (no centering needed).
    /// "Velocity": wheel angle away from center sets pointer speed (needs a centering spring in Pit House).</summary>
    public string WheelMode { get; set; } = "Delta";
    public double WheelSensitivity { get; set; } = 5.0;   // 1..10
    public double WheelVelocitySpeed { get; set; } = 1500; // px/s at full lock (velocity mode)
    public double WheelDeadzone { get; set; } = 0.03;      // velocity mode
    // per pedal tuning (physical pedals: gas and brake)
    public double GasSpeed { get; set; } = 1400;           // px/s at full pedal
    public double GasCurve { get; set; } = 2.0;            // 1 = linear, 2 = fine near rest, 3+ = very fine
    public double GasDeadzone { get; set; } = 0.06;
    public double BrakeSpeed { get; set; } = 1400;
    public double BrakeCurve { get; set; } = 2.0;
    public double BrakeDeadzone { get; set; } = 0.06;
    public double PedalDeadzone { get; set; } = 0.06;      // clutch / scroll pedals
    /// <summary>Press gas and brake together: pointer jumps to the centre of the screen and flashes.</summary>
    public bool BothPedalsCentre { get; set; } = true;

    /// <summary>Which buttons click: "Paddles" (right paddle = left click, left paddle = right click; A/B = Enter/Esc),
    /// "AB" (A = left click, B = right click; paddles become Enter/Esc), or "BA" (B = left click, A = right click).</summary>
    public string ClickButtons { get; set; } = "Paddles";
    public static readonly (string id, string label)[] ClickLayouts =
    {
        ("Paddles", "Paddles click (right = left click, left = right click)"),
        ("AB", "A = left click, B = right click (paddles = Enter / Esc)"),
        ("BA", "B = left click, A = right click (paddles = Enter / Esc)"),
    };

    /// <summary>Rewrites the click / Enter / Esc bindings for the chosen click layout (R3 preset button numbers).</summary>
    public void ApplyClickLayout(string id)
    {
        ClickButtons = id;
        InputRef A() => Btn(1, "A");
        InputRef B() => Btn(2, "B");
        InputRef RP() => Btn(14, "Right paddle");
        InputRef LP() => Btn(13, "Left paddle");
        switch (id)
        {
            case "AB":
                Get("LeftClick").Input = A(); Get("RightClick").Input = B();
                Get("Enter").Input = RP(); Get("Escape").Input = LP(); break;
            case "BA":
                Get("LeftClick").Input = B(); Get("RightClick").Input = A();
                Get("Enter").Input = RP(); Get("Escape").Input = LP(); break;
            default:
                Get("LeftClick").Input = RP(); Get("RightClick").Input = LP();
                Get("Enter").Input = A(); Get("Escape").Input = B(); break;
        }
    }

    public static InputRef Btn(int n, string name) => new() { Control = $"B9.{n}", DeviceName = name };
    public double WheelAccel { get; set; } = 1.0;          // 0 = none, 1 = normal, 2 = strong
    /// <summary>Swap pedal directions: throttle moves the pointer UP and brake moves it DOWN.</summary>
    public bool SwapPedals { get; set; }

    /// <summary>What moves the pointer:
    /// "WheelPedals" = wheel left/right, pedals up/down (default)
    /// "WheelDpad"   = hybrid: wheel left/right, D-pad up/down
    /// "Dpad"        = D-pad only (all four directions)
    /// "All"         = wheel, pedals and D-pad all at once.
    /// When the D-pad moves the pointer it no longer sends arrow keys (except to navigate the on-screen keyboard).</summary>
    public string PointerLayout { get; set; } = "WheelPedals";
    public double DpadSpeed { get; set; } = 650;    // px/s at full speed
    public double DpadStartSpeed { get; set; } = 60; // px/s right after pressing (fine positioning)
    public double DpadRamp { get; set; } = 1.5;     // seconds from start speed to full speed
    public int ArrowRepeatDelay { get; set; } = 450; // ms before a held D-pad arrow starts repeating
    public double ArrowRepeatRate { get; set; } = 8; // repeats per second while held
    /// <summary>Open the on-screen keyboard automatically when a text box gets focus (and close it when focus leaves).</summary>
    public bool AutoKeyboard { get; set; } = true;
    /// <summary>Console-style navigation: in Start, search, Alt+Tab, menus and dialogs the D-pad sends arrows and A/B select/back.</summary>
    public bool MenuMode { get; set; } = true;

    public static readonly (string id, string label)[] PointerLayouts =
    {
        ("WheelPedals", "Wheel ↔  +  pedals ↕"),
        ("Dpad", "D-pad (↔ and ↕)"),
        ("WheelDpad", "Hybrid: wheel ↔  +  D-pad ↕"),
    };

    /// <summary>"Mouse" = the wheel / pedals / D-pad drive the pointer (per PointerLayout).
    /// "Console" = no pointer: the D-pad jumps between buttons and links, A selects, B goes back,
    /// the wheel and pedals scroll, the paddles switch tabs. Toggle with START.</summary>
    public string NavMode { get; set; } = "Mouse";
    [System.Text.Json.Serialization.JsonIgnore] public bool Console => NavMode == "Console";
    [System.Text.Json.Serialization.JsonIgnore] public bool WheelMovesPointer => !Console && PointerLayout != "Dpad";
    [System.Text.Json.Serialization.JsonIgnore] public bool PedalsMovePointer => !Console && PointerLayout is "WheelPedals" or "All";
    [System.Text.Json.Serialization.JsonIgnore] public bool DpadHorizontal => !Console && PointerLayout is "Dpad" or "All";
    [System.Text.Json.Serialization.JsonIgnore] public bool DpadVertical => !Console && PointerLayout is "Dpad" or "WheelDpad" or "All";
    public double ScrollSpeed { get; set; } = 5.0;         // 1..10
    public bool PauseInFullscreenGames { get; set; } = true;
    public string PauseForApps { get; set; } = "acc.exe; iracingsim64dx11.exe; f1_24.exe; f1_25.exe; ac2-win64-shipping.exe; assettocorsa.exe; acs.exe; ams2avx.exe; beamng.drive.x64.exe; forzahorizon5.exe; dirtrally2.exe; rrre64.exe";
    public bool OskControllerNav { get; set; } = true;
    public bool FirstRunDone { get; set; }

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WheelDesk");
    public static string FilePath => Path.Combine(Dir, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json);
                if (s != null && s.Version >= CurrentVersion) { s.EnsureAllActions(); return s; }
            }
        }
        catch { /* corrupt file: fall back to defaults */ }
        var d = Defaults();
        d.EnsureAllActions();
        return d;
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }

    public Binding Get(string action) => Bindings.First(b => b.Action == action);

    public void EnsureAllActions()
    {
        foreach (var a in Actions.All)
            if (Bindings.All(b => b.Action != a.Id))
                Bindings.Add(new Binding { Action = a.Id, Keys = a.DefaultKeys });
        Bindings = Bindings.Where(b => Actions.ById.ContainsKey(b.Action))
            .OrderBy(b => Actions.All.FindIndex(a => a.Id == b.Action)).ToList();
    }

    /// <summary>
    /// Built-in layout for the MOZA R3 wheel (the one with A/B/X/Y, N, WIP, FL, PL, BOX, P, CAM, R, RADIO,
    /// START, S1, S2, HOME, MENU, D-pad and two paddles) with the pedals plugged into the base.
    /// Button numbers are the ones Windows reports for this wheel (published R3 presets):
    /// 1 A, 2 B, 3 X, 4 Y, 13 left paddle, 14 right paddle, 19 N, 20 WIP, 21 FL, 22 CAM, 23 RADIO,
    /// 24 S1, 25 HOME, 32 P, 33 BOX, 34 PL, 35 R, 36 START, 37 S2, 38 MENU. D-pad = hat.
    /// Axes: X steering, Z gas, Rz brake, Slider clutch.
    /// </summary>
    public static Settings Defaults()
    {
        var s = new Settings();
        s.EnsureAllActions();
        // D-pad: hat switch, with buttons 5-8 (up/right/down/left) as a fallback some presets report
        InputRef Hat(string d, string name) => new() { Control = $"H1.39.0.{d}", DeviceName = name,
            Alternatives = new() { "B9." + (d switch { "U" => 5, "R" => 6, "D" => 7, _ => 8 }) } };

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
        s.Get("ShowDesktop").Input = Btn(3, "X");
        s.Get("AltTab").Input = Btn(4, "Y");
        s.Get("Start").Input = Btn(33, "BOX");
        s.Get("ModeToggle").Input = Btn(36, "START");
        s.Get("TaskView").Input = Btn(32, "P");
        s.Get("ConPrevTab").Input = Btn(13, "Left paddle (console)");
        s.Get("ConNextTab").Input = Btn(14, "Right paddle (console)");
        s.Get("LayerVertical").Input = Btn(35, "R (hold)");
        s.Get("Paste").Input = Btn(34, "PL");
        // menu mode (Start, search, Alt+Tab, menus, dialogs): A selects, B goes back, even when A/B are set to click
        s.Get("MenuSelect").Input = Btn(1, "A (in menus)");
        s.Get("NavSelect").Input = Btn(1, "A (console)");
        s.Get("NavBack").Input = Btn(2, "B (console)");
        s.Get("MenuBack").Input = Btn(2, "B (in menus)");
        // keyboard open: Xbox-style controls
        s.Get("OskEnter").Input = Btn(1, "A (keyboard open)");
        s.Get("OskExit").Input = Btn(2, "B (keyboard open)");
        s.Get("OskBackspace").Input = Btn(3, "X (keyboard open)");
        s.Get("OskSpace").Input = Btn(4, "Y (keyboard open)");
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
}

public sealed record ActionDef(string Id, string Label, ActionKind Kind, string DefaultKeys = "", string Hint = "", bool Repeat = false, bool InQuickSetup = false);

public static class Actions
{
    public static readonly List<ActionDef> All = new()
    {
        // ---- axes ----
        new("PointerX", "Steering → move pointer left/right", ActionKind.Axis, Hint: "Turn the wheel to the RIGHT about a quarter turn, then let it go back", InQuickSetup: true),
        new("PointerDown", "Pedal → move pointer down", ActionKind.Axis, Hint: "Press the THROTTLE pedal all the way, then release", InQuickSetup: true),
        new("PointerUp", "Pedal → move pointer up", ActionKind.Axis, Hint: "Press the BRAKE pedal all the way, then release", InQuickSetup: true),
        new("ScrollDownAxis", "Pedal → scroll down", ActionKind.Axis, Hint: "Press the pedal you want for scrolling (e.g. clutch), then release"),
        new("ScrollUpAxis", "Pedal → scroll up", ActionKind.Axis, Hint: "Press the pedal you want for scrolling up, then release"),
        // ---- layers ----
        new("LayerVertical", "Hold: steering moves pointer up/down", ActionKind.Button, Hint: "Press the button/paddle to HOLD for vertical steering", InQuickSetup: true),
        new("LayerScroll", "Hold: steering scrolls", ActionKind.Button, Hint: "Press the button/paddle to HOLD for scrolling with the wheel", InQuickSetup: true),
        // ---- mouse ----
        new("LeftClick", "Left click (hold to drag)", ActionKind.Button, Hint: "Press the button for LEFT CLICK", InQuickSetup: true),
        new("RightClick", "Right click", ActionKind.Button, Hint: "Press the button for RIGHT CLICK", InQuickSetup: true),
        new("MiddleClick", "Middle click", ActionKind.Button, Hint: "Press the button for MIDDLE CLICK"),
        new("DoubleClick", "Double click", ActionKind.Button, Hint: "Press the button for DOUBLE CLICK"),
        new("ScrollUpBtn", "Scroll up (button)", ActionKind.Button, Hint: "Press the button to scroll up", Repeat: true),
        new("ScrollDownBtn", "Scroll down (button)", ActionKind.Button, Hint: "Press the button to scroll down", Repeat: true),
        // ---- keyboard / windows ----
        new("KeyboardToggle", "Show / hide on-screen keyboard", ActionKind.Button, Hint: "Press the button to open the on-screen KEYBOARD", InQuickSetup: true),
        new("OskPress", "Keyboard open: type highlighted key", ActionKind.Button, Hint: "Press the button that TYPES the highlighted keyboard key", InQuickSetup: true),
        new("OskEnter", "Keyboard open: Enter and close keyboard", ActionKind.Button, "Enter"),
        new("OskExit", "Keyboard open: leave text box (Esc) and close keyboard", ActionKind.Button, "Escape"),
        new("OskBackspace", "Keyboard open: backspace", ActionKind.Button, "Back", Hint: "Press the button for BACKSPACE while the keyboard is open", Repeat: true),
        new("OskSpace", "Keyboard open: space", ActionKind.Button, Repeat: true),
        new("ModeToggle", "Switch Console mode / Mouse mode", ActionKind.Button),
        new("NavSelect", "Console mode: select the highlighted item", ActionKind.Button),
        new("NavBack", "Console mode: back (Esc)", ActionKind.Button, "Escape"),
        new("ConPrevTab", "Console mode: previous tab (Ctrl+Shift+Tab)", ActionKind.Button, "Ctrl+Shift+Tab"),
        new("ConNextTab", "Console mode: next tab (Ctrl+Tab)", ActionKind.Button, "Ctrl+Tab"),
        new("MenuSelect", "In menus (Start, search, Alt+Tab): select", ActionKind.Button, "Enter"),
        new("MenuBack", "In menus: back / close", ActionKind.Button, "Escape"),
        new("AltTab", "Switch app (Alt+Tab, tap again for next)", ActionKind.Button, Hint: "Press the button for SWITCH APP (Alt+Tab)", InQuickSetup: true),
        new("AltShiftTab", "Switch app backwards", ActionKind.Button, Hint: "Press the button for switching app backwards"),
        new("Up", "Arrow up", ActionKind.Button, "Up", Repeat: true),
        new("Down", "Arrow down", ActionKind.Button, "Down", Repeat: true),
        new("Left", "Arrow left", ActionKind.Button, "Left", Repeat: true),
        new("Right", "Arrow right", ActionKind.Button, "Right", Repeat: true),
        new("Enter", "Enter", ActionKind.Button, "Enter", Hint: "Press the button for ENTER", InQuickSetup: true),
        new("Escape", "Escape / back", ActionKind.Button, "Escape", Hint: "Press the button for ESCAPE", InQuickSetup: true),
        new("Backspace", "Backspace", ActionKind.Button, "Back", Repeat: true),
        new("Tab", "Tab", ActionKind.Button, "Tab"),
        new("Start", "Start menu (Win)", ActionKind.Button, "LWin", Hint: "Press the button for the START MENU", InQuickSetup: true),
        new("TaskView", "Task view (Win+Tab)", ActionKind.Button, "LWin+Tab"),
        new("ShowDesktop", "Show desktop (Win+D)", ActionKind.Button, "LWin+D"),
        new("BrowserBack", "Back (Alt+Left)", ActionKind.Button, "Alt+Left"),
        new("BrowserForward", "Forward (Alt+Right)", ActionKind.Button, "Alt+Right"),
        new("CloseWindow", "Close window (Alt+F4)", ActionKind.Button, "Alt+F4"),
        new("VolumeUp", "Volume up", ActionKind.Button, "VolumeUp", Repeat: true),
        new("VolumeDown", "Volume down", ActionKind.Button, "VolumeDown", Repeat: true),
        new("PlayPause", "Play / pause media", ActionKind.Button, "MediaPlayPause"),
        new("Copy", "Copy (Ctrl+C)", ActionKind.Button, "Ctrl+C"),
        new("Paste", "Paste (Ctrl+V)", ActionKind.Button, "Ctrl+V"),
        new("VoiceTyping", "Voice typing (Win+H)", ActionKind.Button, "LWin+H"),
        new("QuickSettings", "Quick settings: volume, Wi-Fi (Win+A)", ActionKind.Button, "LWin+A"),
        new("Testpad", "Open the tuning testpad", ActionKind.Button),
        new("FindPointer", "Find pointer (centre + flash)", ActionKind.Button),
        new("Custom1", "Custom keys 1", ActionKind.Button, "Ctrl+Z"),
        new("Custom2", "Custom keys 2", ActionKind.Button, "Ctrl+Shift+T"),
        new("Custom3", "Custom keys 3", ActionKind.Button, "Ctrl+W"),
        new("Custom4", "Custom keys 4", ActionKind.Button, "Ctrl+T"),
        new("MappingToggle", "Pause / resume WheelDesk (hold 1.5 s)", ActionKind.Button, Hint: "Press the button (or combo) that PAUSES WheelDesk, e.g. for games"),
    };

    public static readonly Dictionary<string, ActionDef> ById = All.ToDictionary(a => a.Id);
    public static bool IsCustom(string id) => id.StartsWith("Custom");
}
