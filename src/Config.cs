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

    public string Describe() =>
        string.IsNullOrEmpty(Control) ? "" :
        $"{HidInput.ControlLabel(Control)}" + (Device == "*" ? " (any device)" : $" · {(DeviceName.Length > 0 ? DeviceName : Device)}");
}

public sealed class Binding
{
    public string Action { get; set; } = "";
    public InputRef? Input { get; set; }
    public string Keys { get; set; } = ""; // only for Custom actions
}

public sealed class Settings
{
    public int Version { get; set; } = 1;
    public List<Binding> Bindings { get; set; } = new();

    /// <summary>"Delta": turning the wheel moves the pointer like a big trackball knob (no centering needed).
    /// "Velocity": wheel angle away from center sets pointer speed (needs a centering spring in Pit House).</summary>
    public string WheelMode { get; set; } = "Delta";
    public double WheelSensitivity { get; set; } = 5.0;   // 1..10
    public double WheelVelocitySpeed { get; set; } = 1500; // px/s at full lock (velocity mode)
    public double WheelDeadzone { get; set; } = 0.03;      // velocity mode
    public double PedalSpeed { get; set; } = 1400;         // px/s at full pedal
    public double PedalDeadzone { get; set; } = 0.06;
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
                if (s != null) { s.EnsureAllActions(); return s; }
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

    /// <summary>Defaults that work on most wheels before running Quick setup:
    /// steering = X axis, D-pad = arrow keys. Everything else is learned in Quick setup.</summary>
    public static Settings Defaults()
    {
        var s = new Settings();
        s.EnsureAllActions();
        s.Get("PointerX").Input = new InputRef { Control = "A1.30.0", Rest = 0.5, Full = 1.0 };
        s.Get("Up").Input = new InputRef { Control = "H1.39.0.U" };
        s.Get("Down").Input = new InputRef { Control = "H1.39.0.D" };
        s.Get("Left").Input = new InputRef { Control = "H1.39.0.L" };
        s.Get("Right").Input = new InputRef { Control = "H1.39.0.R" };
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
        new("OskPress", "On-screen keyboard: type highlighted key", ActionKind.Button, Hint: "Press the button that TYPES the highlighted keyboard key", InQuickSetup: true),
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
        new("Custom1", "Custom keys 1", ActionKind.Button, "Ctrl+C"),
        new("Custom2", "Custom keys 2", ActionKind.Button, "Ctrl+V"),
        new("Custom3", "Custom keys 3", ActionKind.Button, "Ctrl+Z"),
        new("Custom4", "Custom keys 4", ActionKind.Button, "LWin+H"),
        new("MappingToggle", "Pause / resume WheelDesk", ActionKind.Button, Hint: "Press the button (or combo) that PAUSES WheelDesk, e.g. for games"),
    };

    public static readonly Dictionary<string, ActionDef> ById = All.ToDictionary(a => a.Id);
    public static bool IsCustom(string id) => id.StartsWith("Custom");
}
