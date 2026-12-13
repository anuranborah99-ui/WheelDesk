using System.Collections.Generic;
using System.Linq;

namespace WheelDesk;

public enum ActionKind { Axis, Button }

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
        new("OskSuggestUp", "Keyboard open: previous suggestion (↑)", ActionKind.Button, "Up", Repeat: true),
        new("OskSuggestDown", "Keyboard open: next suggestion (↓)", ActionKind.Button, "Down", Repeat: true),
        new("ModeToggle", "Switch Console mode / Mouse mode", ActionKind.Button),
        new("NavSelect", "Console mode: select the highlighted item", ActionKind.Button),
        new("NavBack", "Console mode: back (Esc)", ActionKind.Button, "Escape"),
        new("ConPrevTab", "Console mode: previous tab (Ctrl+Shift+Tab)", ActionKind.Button, "Ctrl+Shift+Tab"),
        new("ConNextTab", "Console mode: next tab (Ctrl+Tab)", ActionKind.Button, "Ctrl+Tab"),
        new("ConPrevApp", "Console mode: previous app", ActionKind.Button),
        new("ConNextApp", "Console mode: next app", ActionKind.Button),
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
        new("OpenApp", "Open WheelDesk (hold 1.5 s)", ActionKind.Button),
        new("MappingToggle", "Pause / resume WheelDesk (hold 1.5 s)", ActionKind.Button, Hint: "Press the button (or combo) that PAUSES WheelDesk, e.g. for games"),
    };

    public static readonly Dictionary<string, ActionDef> ById = All.ToDictionary(a => a.Id);

    /// <summary>Groups shown in Settings, in display order.</summary>
    public static readonly (string name, string[] ids)[] Categories =
    {
        ("Pointer & clicks", new[] { "PointerX", "PointerDown", "PointerUp", "LayerVertical", "LeftClick", "RightClick", "MiddleClick", "DoubleClick", "FindPointer" }),
        ("Scrolling", new[] { "LayerScroll", "ScrollDownAxis", "ScrollUpAxis", "ScrollUpBtn", "ScrollDownBtn" }),
        ("Navigation: D-pad, menus and console mode", new[] { "ModeToggle", "Up", "Down", "Left", "Right", "Enter", "Escape", "Tab", "NavSelect", "NavBack", "ConPrevTab", "ConNextTab", "ConPrevApp", "ConNextApp", "MenuSelect", "MenuBack" }),
        ("Keyboard & typing", new[] { "KeyboardToggle", "OskPress", "OskEnter", "OskExit", "OskBackspace", "OskSpace", "OskSuggestUp", "OskSuggestDown", "Backspace", "VoiceTyping" }),
        ("Windows & apps", new[] { "Start", "AltTab", "AltShiftTab", "TaskView", "ShowDesktop", "QuickSettings", "BrowserBack", "BrowserForward", "CloseWindow" }),
        ("Editing", new[] { "Copy", "Paste" }),
        ("Media & volume", new[] { "VolumeUp", "VolumeDown", "PlayPause" }),
        ("Custom key combos", new[] { "Custom1", "Custom2", "Custom3", "Custom4" }),
        ("WheelDesk", new[] { "OpenApp", "MappingToggle", "Testpad" }),
    };

    public static string CategoryOf(string id) =>
        Categories.FirstOrDefault(c => c.ids.Contains(id)).name ?? "Other";
    public static bool IsCustom(string id) => id.StartsWith("Custom");
}
