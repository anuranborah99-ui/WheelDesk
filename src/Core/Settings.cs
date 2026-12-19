using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WheelDesk;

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

/// <summary>Everything the user can change. Saved as JSON in %APPDATA%\WheelDesk\settings.json.</summary>
public sealed class Settings
{
    /// <summary>Bumped when the default layout changes incompatibly; older files are replaced by the defaults.</summary>
    public const int CurrentVersion = 8;
    public int Version { get; set; } = CurrentVersion;
    public List<Binding> Bindings { get; set; } = new();
    public bool FirstRunDone { get; set; }

    // ---------- modes ----------
    /// <summary>"Mouse" = the wheel / pedals / D-pad drive the pointer (see <see cref="PointerLayout"/>).
    /// "Console" = no pointer: the D-pad jumps between buttons and links, A selects, B goes back,
    /// the wheel and pedals scroll, the paddles switch tabs.</summary>
    public string NavMode { get; set; } = "Mouse";

    /// <summary>Mouse mode only. "WheelPedals" = wheel left/right + pedals up/down, "Dpad" = D-pad in all four
    /// directions, "WheelDpad" = hybrid (wheel left/right + D-pad up/down).</summary>
    public string PointerLayout { get; set; } = "WheelPedals";

    public static readonly (string id, string label)[] PointerLayouts =
    {
        ("WheelPedals", "Wheel ↔  +  pedals ↕"),
        ("Dpad", "D-pad (↔ and ↕)"),
        ("WheelDpad", "Hybrid: wheel ↔  +  D-pad ↕"),
    };

    /// <summary>Which buttons click: "Paddles", "AB" (A left / B right) or "BA" (B left / A right).</summary>
    public string ClickButtons { get; set; } = "Paddles";

    public static readonly (string id, string label)[] ClickLayouts =
    {
        ("Paddles", "Paddles click (right = left click, left = right click)"),
        ("AB", "A = left click, B = right click (paddles = Enter / Esc)"),
        ("BA", "B = left click, A = right click (paddles = Enter / Esc)"),
    };

    [JsonIgnore] public bool IsConsole => NavMode == "Console";
    [JsonIgnore] public bool WheelMovesPointer => !IsConsole && PointerLayout != "Dpad";
    [JsonIgnore] public bool PedalsMovePointer => !IsConsole && PointerLayout == "WheelPedals";
    [JsonIgnore] public bool DpadHorizontal => !IsConsole && PointerLayout == "Dpad";
    [JsonIgnore] public bool DpadVertical => !IsConsole && PointerLayout is "Dpad" or "WheelDpad";

    // ---------- steering ----------
    /// <summary>"Delta": turning the wheel moves the pointer like a big knob (no centring needed).
    /// "Velocity": wheel angle away from centre sets the pointer speed (needs a centring spring in Pit House).</summary>
    public string WheelMode { get; set; } = "Delta";
    public double WheelSensitivity { get; set; } = 5.0;     // pixels per 0.1 % of rotation (delta mode)
    public double WheelAccel { get; set; } = 1.0;           // 0 = none, 1 = normal, up to 3
    public double WheelVelocitySpeed { get; set; } = 1500;  // px/s at full lock (velocity mode)
    public double WheelDeadzone { get; set; } = 0.03;       // velocity mode

    // ---------- pedals (physical gas and brake, each with its own feel) ----------
    public double GasSpeed { get; set; } = 1400;            // px/s at full pedal
    public double GasCurve { get; set; } = 2.0;             // 1 = linear, 2+ = finer near rest
    public double GasDeadzone { get; set; } = 0.06;
    public double BrakeSpeed { get; set; } = 1400;
    public double BrakeCurve { get; set; } = 2.0;
    public double BrakeDeadzone { get; set; } = 0.06;
    public double PedalDeadzone { get; set; } = 0.06;       // clutch / scroll pedals
    /// <summary>Gas moves the pointer up and brake moves it down.</summary>
    public bool SwapPedals { get; set; }
    /// <summary>Press gas and brake together: the pointer jumps to the centre of the screen and flashes.</summary>
    public bool BothPedalsCentre { get; set; } = true;

    // ---------- D-pad ----------
    public double DpadSpeed { get; set; } = 650;            // px/s at full speed
    public double DpadStartSpeed { get; set; } = 60;        // px/s right after pressing (fine positioning)
    public double DpadRamp { get; set; } = 1.5;             // seconds from start speed to full speed
    public int ArrowRepeatDelay { get; set; } = 450;        // ms before a held button starts repeating
    public double ArrowRepeatRate { get; set; } = 8;        // repeats per second while held

    // ---------- behaviour ----------
    public double ScrollSpeed { get; set; } = 5.0;
    /// <summary>Open the on-screen keyboard when a text box gets focus, close it when focus leaves.</summary>
    public bool AutoKeyboard { get; set; } = true;

    // ---------- which controllers WheelDesk listens to ----------
    /// <summary>MOZA Racing's USB vendor id. By default only MOZA devices drive the PC.</summary>
    public const string MozaVendor = "346E";
    /// <summary>Other controllers ("VVVV:PPPP") the user switched on in Settings › Devices.</summary>
    public List<string> AllowedDevices { get; set; } = new();
    /// <summary>Log every button press and check (for tracking down a problem).</summary>
    public bool VerboseLogging { get; set; }
    /// <summary>Controllers the user switched off (including MOZA ones).</summary>
    public List<string> BlockedDevices { get; set; } = new();

    public static bool IsMoza(string key) => key.StartsWith(MozaVendor + ":", StringComparison.OrdinalIgnoreCase);
    public bool Accepts(string key) =>
        !BlockedDevices.Contains(key, StringComparer.OrdinalIgnoreCase) &&
        (IsMoza(key) || AllowedDevices.Contains(key, StringComparer.OrdinalIgnoreCase));
    /// <summary>Also open the keyboard by itself in the Start menu and Windows search (off: press HOME there).</summary>
    public bool KeyboardInStartSearch { get; set; } = false;
    /// <summary>While the keyboard is open: gas types a space, brake deletes (backspace).</summary>
    public bool PedalsTypeInKeyboard { get; set; } = true;
    /// <summary>D-pad moves the on-screen keyboard highlight while it is open.</summary>
    public bool OskControllerNav { get; set; } = true;
    /// <summary>In Start, search, Alt+Tab and menus the D-pad sends arrows and A/B select / go back.</summary>
    public bool MenuMode { get; set; } = true;
    public bool PauseInFullscreenGames { get; set; } = true;
    public string PauseForApps { get; set; } = "acc.exe; iracingsim64dx11.exe; f1_24.exe; f1_25.exe; ac2-win64-shipping.exe; assettocorsa.exe; acs.exe; ams2avx.exe; beamng.drive.x64.exe; forzahorizon5.exe; dirtrally2.exe; rrre64.exe";

    // ---------- persistence ----------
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
                if (s != null && s.Version == 5)
                {
                    // v6: MOZA's diagram numbers X = 4 and Y = 3 (v5 had them the other way round)
                    foreach (var b in s.Bindings)
                        if (b.Input != null && b.Input.Device == "*")
                        {
                            if (b.Input.Control == "B9.3") b.Input.Control = "B9.4";
                            else if (b.Input.Control == "B9.4") b.Input.Control = "B9.3";
                        }
                    s.Version = 6;
                }
                if (s != null && s.Version == 6)
                {
                    // v7: in console mode the paddles switch apps directly instead of tabs
                    s.EnsureAllActions();
                    foreach (var (tab, app) in new[] { ("ConPrevTab", "ConPrevApp"), ("ConNextTab", "ConNextApp") })
                    {
                        var t = s.Get(tab);
                        if (t.Input != null && s.Get(app).Input == null) { s.Get(app).Input = t.Input; t.Input = null; }
                    }
                    s.Version = 7;
                }
                if (s != null && s.Version == 7)
                {
                    // v8: holding START opens WheelDesk (a tap still switches modes)
                    s.EnsureAllActions();
                    var open = s.Get("OpenApp");
                    if (open.Input == null && !s.Bindings.Any(b => b.Action == "MappingToggle" && b.Input?.Control == "B9.36"))
                        open.Input = MozaR3Preset.Btn(36, "START (hold 1.5 s)");
                    // while typing, the paddles step through suggestions (address bar, search)
                    if (s.Get("OskSuggestUp").Input == null) s.Get("OskSuggestUp").Input = MozaR3Preset.Btn(13, "Left paddle (keyboard open)");
                    if (s.Get("OskSuggestDown").Input == null) s.Get("OskSuggestDown").Input = MozaR3Preset.Btn(14, "Right paddle (keyboard open)");
                    s.Version = 8;
                }
                if (s != null && s.Version >= CurrentVersion) { s.EnsureAllActions(); return s; }
            }
        }
        catch { /* unreadable file: start from the defaults */ }
        return Defaults();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }

    public static Settings Defaults() => MozaR3Preset.Create();

    public Binding Get(string action) => Bindings.First(b => b.Action == action);

    /// <summary>Adds a binding row for every known action and drops rows for actions that no longer exist.</summary>
    public void EnsureAllActions()
    {
        foreach (var a in Actions.All)
            if (Bindings.All(b => b.Action != a.Id))
                Bindings.Add(new Binding { Action = a.Id, Keys = a.DefaultKeys });
        Bindings = Bindings.Where(b => Actions.ById.ContainsKey(b.Action))
            .OrderBy(b => Actions.All.FindIndex(a => a.Id == b.Action)).ToList();
    }

    public void ApplyClickLayout(string id) => MozaR3Preset.ApplyClickLayout(this, id);
}
