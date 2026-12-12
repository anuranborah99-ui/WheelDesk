using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WheelDesk;

/// <summary>Synthesizes keyboard and mouse input with SendInput.</summary>
public static class KeySender
{
    private static readonly int InputSize = Marshal.SizeOf<Native.INPUT>();

    private static readonly HashSet<ushort> Extended = new()
    {
        (ushort)Keys.Up, (ushort)Keys.Down, (ushort)Keys.Left, (ushort)Keys.Right, (ushort)Keys.Home, (ushort)Keys.End,
        (ushort)Keys.PageUp, (ushort)Keys.PageDown, (ushort)Keys.Insert, (ushort)Keys.Delete, (ushort)Keys.LWin,
        (ushort)Keys.RWin, (ushort)Keys.Apps, (ushort)Keys.RControlKey, (ushort)Keys.RMenu, (ushort)Keys.Divide,
        (ushort)Keys.NumLock, (ushort)Keys.PrintScreen, (ushort)Keys.VolumeUp, (ushort)Keys.VolumeDown,
        (ushort)Keys.VolumeMute, (ushort)Keys.MediaPlayPause, (ushort)Keys.MediaNextTrack, (ushort)Keys.MediaPreviousTrack,
        (ushort)Keys.MediaStop, (ushort)Keys.BrowserBack, (ushort)Keys.BrowserForward,
    };

    /// <summary>Parses "Ctrl+Shift+Esc", "LWin+D", "Alt+F4", "VolumeUp" into virtual-key codes.</summary>
    public static List<ushort> Parse(string spec)
    {
        var list = new List<ushort>();
        if (string.IsNullOrWhiteSpace(spec)) return list;
        foreach (var raw in spec.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string t = raw.ToLowerInvariant();
            ushort vk = t switch
            {
                "ctrl" or "control" => (ushort)Keys.ControlKey,
                "shift" => (ushort)Keys.ShiftKey,
                "alt" => (ushort)Keys.Menu,
                "win" or "windows" or "lwin" => (ushort)Keys.LWin,
                "esc" => (ushort)Keys.Escape,
                "del" => (ushort)Keys.Delete,
                "backspace" => (ushort)Keys.Back,
                "pgup" => (ushort)Keys.PageUp,
                "pgdn" => (ushort)Keys.PageDown,
                "volup" => (ushort)Keys.VolumeUp,
                "voldown" => (ushort)Keys.VolumeDown,
                "mute" => (ushort)Keys.VolumeMute,
                "playpause" => (ushort)Keys.MediaPlayPause,
                "next" => (ushort)Keys.MediaNextTrack,
                "prev" => (ushort)Keys.MediaPreviousTrack,
                _ => 0
            };
            if (vk == 0)
            {
                if (raw.Length == 1 && char.IsDigit(raw[0])) vk = (ushort)raw[0];
                else if (raw.Length == 1 && char.IsLetter(raw[0])) vk = (ushort)char.ToUpperInvariant(raw[0]);
                else if (Enum.TryParse<Keys>(raw, true, out var k)) vk = (ushort)k;
            }
            if (vk != 0) list.Add(vk);
        }
        return list;
    }

    private static Native.INPUT Key(ushort vk, bool up)
    {
        uint flags = up ? Native.KEYEVENTF_KEYUP : 0;
        if (Extended.Contains(vk)) flags |= Native.KEYEVENTF_EXTENDEDKEY;
        return new Native.INPUT
        {
            type = Native.INPUT_KEYBOARD,
            u = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = vk, wScan = (ushort)Native.MapVirtualKey(vk, 0), dwFlags = flags } }
        };
    }

    public static void KeyDown(ushort vk) => Send(Key(vk, false));
    public static void KeyUp(ushort vk) => Send(Key(vk, true));

    public static void ComboDown(IList<ushort> vks)
    {
        var arr = new Native.INPUT[vks.Count];
        for (int i = 0; i < vks.Count; i++) arr[i] = Key(vks[i], false);
        Send(arr);
    }

    public static void ComboUp(IList<ushort> vks)
    {
        var arr = new Native.INPUT[vks.Count];
        for (int i = 0; i < vks.Count; i++) arr[i] = Key(vks[vks.Count - 1 - i], true);
        Send(arr);
    }

    public static void Tap(IList<ushort> vks) { ComboDown(vks); ComboUp(vks); }

    /// <summary>Types a character directly (works for any layout / symbol).</summary>
    public static void TypeChar(char c)
    {
        Send(new Native.INPUT { type = Native.INPUT_KEYBOARD, u = new Native.InputUnion { ki = new Native.KEYBDINPUT { wScan = c, dwFlags = Native.KEYEVENTF_UNICODE } } },
             new Native.INPUT { type = Native.INPUT_KEYBOARD, u = new Native.InputUnion { ki = new Native.KEYBDINPUT { wScan = c, dwFlags = Native.KEYEVENTF_UNICODE | Native.KEYEVENTF_KEYUP } } });
    }

    public static void MouseMove(int dx, int dy)
    {
        if (dx == 0 && dy == 0) return;
        Send(new Native.INPUT { type = Native.INPUT_MOUSE, u = new Native.InputUnion { mi = new Native.MOUSEINPUT { dx = dx, dy = dy, dwFlags = Native.MOUSEEVENTF_MOVE } } });
    }

    public static void MouseFlags(uint flags) =>
        Send(new Native.INPUT { type = Native.INPUT_MOUSE, u = new Native.InputUnion { mi = new Native.MOUSEINPUT { dwFlags = flags } } });

    public static void Scroll(int amount, bool horizontal = false)
    {
        if (amount == 0) return;
        Send(new Native.INPUT
        {
            type = Native.INPUT_MOUSE,
            u = new Native.InputUnion { mi = new Native.MOUSEINPUT { mouseData = unchecked((uint)amount), dwFlags = horizontal ? Native.MOUSEEVENTF_HWHEEL : Native.MOUSEEVENTF_WHEEL } }
        });
    }

    /// <summary>
    /// Set when Windows refused our input (an app running as administrator is in front: UIPI).
    /// The engine pauses and, once a normal app is back in front, calls <see cref="ReleaseStuck"/>.
    /// </summary>
    public static volatile bool Blocked;

    private static void Send(params Native.INPUT[] inputs)
    {
        if (inputs.Length == 0) return;
        if (Native.SendInput((uint)inputs.Length, inputs, InputSize) == 0) Blocked = true;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);

    /// <summary>
    /// Lets go of every modifier key and mouse button Windows still thinks is held. A release we sent while an
    /// admin app was in front was thrown away, which leaves Alt / Ctrl / Win or a mouse button stuck down and
    /// makes everything act strangely afterwards.
    /// </summary>
    public static void ReleaseStuck()
    {
        foreach (ushort vk in new ushort[] { 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C }) // shifts, ctrls, alts, wins
            if ((GetAsyncKeyState(vk) & 0x8000) != 0) KeyUp(vk);
        if ((GetAsyncKeyState(0x01) & 0x8000) != 0) MouseFlags(Native.MOUSEEVENTF_LEFTUP);
        if ((GetAsyncKeyState(0x02) & 0x8000) != 0) MouseFlags(Native.MOUSEEVENTF_RIGHTUP);
        if ((GetAsyncKeyState(0x04) & 0x8000) != 0) MouseFlags(Native.MOUSEEVENTF_MIDDLEUP);
    }
}
