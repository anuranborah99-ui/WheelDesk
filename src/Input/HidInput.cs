using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace WheelDesk;

/// <summary>Live state of one HID game controller (wheel base, pedals, button box...).</summary>
public sealed class DeviceState
{
    public string Key = "";            // "VVVV:PPPP"
    public string Name = "";           // product string
    public bool HasHat;                // wheel bases expose the wheel's D-pad as a hat; pedal boxes don't
    public readonly Dictionary<string, double> Axes = new();      // control id -> 0..1
    public readonly Dictionary<string, string> AxisNames = new(); // control id -> label
    public readonly HashSet<string> Pressed = new();               // button / hat-direction ids

    public DeviceState Clone()
    {
        var d = new DeviceState { Key = Key, Name = Name, HasHat = HasHat };
        foreach (var kv in Axes) d.Axes[kv.Key] = kv.Value;
        foreach (var kv in AxisNames) d.AxisNames[kv.Key] = kv.Value;
        foreach (var p in Pressed) d.Pressed.Add(p);
        return d;
    }
}

/// <summary>
/// Reads every HID joystick / gamepad / multi-axis controller through Windows Raw Input.
/// Works in the background (RIDEV_INPUTSINK), needs no drivers beyond what Windows already uses,
/// and has no 32-button / 6-axis limit like the old WinMM joystick API.
/// </summary>
public sealed class HidInput : IDisposable
{
    private sealed class ValueCap
    {
        public ushort Page, Usage, Link;
        public int LogMin, LogMax, Bits;
        public string Id = "", Label = "";
        public bool IsHat;
    }

    private sealed class Dev
    {
        public byte[] Preparsed = Array.Empty<byte>();
        public List<(ushort page, ushort link, int max)> ButtonPages = new();
        public List<ValueCap> Values = new();
        public DeviceState State = new();
        public long Reports, LastMs;
    }

    private readonly Dictionary<IntPtr, Dev> _devs = new();
    private long _version;
    /// <summary>Goes up by one for every report, so readers can skip copying when nothing changed.</summary>
    public long Version => System.Threading.Interlocked.Read(ref _version);
    /// <summary>Signalled on every report: lets the engine sleep while the wheel is untouched.</summary>
    public readonly System.Threading.AutoResetEvent InputArrived = new(false);
    private readonly object _lock = new();
    [ThreadStatic] private static byte[]? _buf; // per raw input thread (a restart starts a new one)

    private const int WM_APP_QUIT = 0x8000 + 0x51;
    private const int WM_APP_PING = 0x8000 + 0x52;
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);

    /// <summary>The hidden window that receives WM_INPUT, on its own thread with its own message loop.</summary>
    private sealed class RawWindow : NativeWindow
    {
        private readonly HidInput _owner;
        public RawWindow(HidInput owner) { _owner = owner; }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_APP_QUIT) { DestroyHandle(); Application.ExitThread(); return; }
            if (m.Msg == WM_APP_PING) { System.Threading.Interlocked.Exchange(ref _owner._pong, (long)m.WParam); return; }
            _owner.OnMessage(ref m);
            base.WndProc(ref m);
        }
    }

    private volatile RawWindow? _win;
    private System.Threading.Thread? _thread;
    private long _pong, _ping;
    private int _generation;
    /// <summary>Raw input reports received since start (all devices).</summary>
    public long Reports => System.Threading.Interlocked.Read(ref _reports);
    private long _reports;
    private long _lastReportMs = Environment.TickCount64;
    private long _lastUsedMs;
    /// <summary>Milliseconds since the last report from a controller WheelDesk listens to (long.MaxValue = never).</summary>
    public long MsSinceUsedReport { get { long t = System.Threading.Interlocked.Read(ref _lastUsedMs); return t == 0 ? long.MaxValue : Environment.TickCount64 - t; } }
    /// <summary>Milliseconds since the last report from any controller.</summary>
    public long MsSinceReport => Environment.TickCount64 - System.Threading.Interlocked.Read(ref _lastReportMs);

    /// <summary>
    /// Raw Input is received on its own thread with its own message loop. If it ran on the UI thread,
    /// anything that blocks that thread (a caption-button press on one of our own windows, a modal
    /// dialog, heavy painting) would stop wheel input: a held paddle would never be released and every
    /// button would go dead.
    /// </summary>
    public HidInput() { StartThread(); }

    private void StartThread()
    {
        Exception? error = null;
        int gen = ++_generation;
        using var ready = new System.Threading.ManualResetEventSlim();
        var t = new System.Threading.Thread(() =>
        {
            var win = new RawWindow(this);
            try
            {
                win.CreateHandle(new CreateParams { Caption = "WheelDeskRawInput" });
                var rid = new[]
                {
                    new Native.RAWINPUTDEVICE { usUsagePage = 1, usUsage = 4, dwFlags = Native.RIDEV_INPUTSINK | Native.RIDEV_DEVNOTIFY, hwndTarget = win.Handle },
                    new Native.RAWINPUTDEVICE { usUsagePage = 1, usUsage = 5, dwFlags = Native.RIDEV_INPUTSINK | Native.RIDEV_DEVNOTIFY, hwndTarget = win.Handle },
                    new Native.RAWINPUTDEVICE { usUsagePage = 1, usUsage = 8, dwFlags = Native.RIDEV_INPUTSINK | Native.RIDEV_DEVNOTIFY, hwndTarget = win.Handle },
                };
                if (!Native.RegisterRawInputDevices(rid, (uint)rid.Length, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>()))
                    throw new InvalidOperationException("RegisterRawInputDevices failed: " + Marshal.GetLastWin32Error());
                _win = win;
            }
            catch (Exception ex) { error = ex; ready.Set(); return; }
            ready.Set();
            Log.Info($"Raw input listening (thread {gen})");
            try { Application.Run(); }   // message loop for this thread only
            catch (Exception ex) { Log.Error("Raw input thread stopped", ex); }
        })
        { IsBackground = true, Name = "WheelDesk raw input " + gen, Priority = System.Threading.ThreadPriority.AboveNormal };
        t.SetApartmentState(System.Threading.ApartmentState.STA);
        t.Start();
        ready.Wait();
        if (error != null) throw error;
        _thread = t;
    }

    /// <summary>
    /// Health check, called about once a second by the watchdog. Returns false (and logs) when the
    /// raw input thread hasn't answered the previous ping for a few seconds.
    /// </summary>
    public bool Ping(out long lagMs)
    {
        long now = Environment.TickCount64;
        long sent = System.Threading.Interlocked.Read(ref _ping), got = System.Threading.Interlocked.Read(ref _pong);
        lagMs = sent != 0 && got < sent ? now - sent : 0;
        if (got >= sent || sent == 0)
        {
            System.Threading.Interlocked.Exchange(ref _ping, now);
            var w = _win;
            if (w != null && w.Handle != IntPtr.Zero && !PostMessage(w.Handle, WM_APP_PING, (IntPtr)now, IntPtr.Zero))
                Log.Throttled("ping", "WARN ", "Could not post to the raw input window: " + Marshal.GetLastWin32Error());
        }
        return lagMs < 3000;
    }

    /// <summary>Forget the outstanding ping (after the PC wakes from sleep).</summary>
    public void ResetPing() { System.Threading.Interlocked.Exchange(ref _ping, 0); System.Threading.Interlocked.Exchange(ref _pong, 0); }

    /// <summary>
    /// Starts a fresh raw input thread and window. Registering again moves Windows' raw input delivery
    /// for this process to the new window, so a stuck old thread no longer matters.
    /// </summary>
    public void Restart(string why)
    {
        Log.Warn("Restarting raw input: " + why);
        var old = _win;
        try
        {
            StartThread();
            System.Threading.Interlocked.Exchange(ref _ping, 0);
            System.Threading.Interlocked.Exchange(ref _pong, 0);
            lock (_lock) { foreach (var d in _devs.Values) { d.State.Pressed.Clear(); } _version++; } // nothing stays held
            InputArrived.Set();
            if (old != null && old.Handle != IntPtr.Zero) PostMessage(old.Handle, WM_APP_QUIT, IntPtr.Zero, IntPtr.Zero);
        }
        catch (Exception ex) { Log.Error("Raw input restart failed", ex); }
    }

    /// <summary>One line per controller for logs and the diagnostic report.</summary>
    public string Describe()
    {
        lock (_lock)
        {
            if (_devs.Count == 0) return "  (no controllers seen yet)";
            return string.Join(Environment.NewLine, _devs.Values.Select(d =>
                $"  {d.State.Key} \"{d.State.Name}\" {(Filter == null || Filter(d.State.Key) ? "used" : "ignored")}, reports {d.Reports}, " +
                $"last {(d.LastMs == 0 ? "never" : (Environment.TickCount64 - d.LastMs) + " ms ago")}, axes {d.Values.Count(v => !v.IsHat)}, " +
                $"button pages {d.ButtonPages.Count}, hat {d.State.HasHat}, held [{string.Join(" ", d.State.Pressed)}]"));
        }
    }

    /// <summary>Which controllers count (by "VVVV:PPPP"). Others are still listed in Settings but drive nothing.</summary>
    public Func<string, bool>? Filter { get; set; }

    /// <summary>Call after the filter's answer changed, so the engine copies the device list again.</summary>
    public void Invalidate() { lock (_lock) _version++; InputArrived.Set(); }

    /// <summary>Copy of the device states (thread-safe). allDevices = include controllers the filter ignores.</summary>
    public List<DeviceState> Snapshot(bool allDevices = false)
    {
        lock (_lock) return _devs.Values.Where(d => allDevices || Filter == null || Filter(d.State.Key)).Select(d => d.State.Clone()).ToList();
    }

    /// <summary>Fills an existing list without reallocating much (used by the 250 Hz engine loop).</summary>
    public void SnapshotInto(Dictionary<string, DeviceState> target)
    {
        lock (_lock)
        {
            target.Clear();
            foreach (var d in _devs.Values)
            {
                var k = d.State.Key;
                if (Filter != null && !Filter(k)) continue; // not one of the controllers WheelDesk listens to
                // two identical devices: keep the first, it's an edge case
                if (!target.ContainsKey(k)) target[k] = d.State.Clone();
            }
        }
    }

    private void OnMessage(ref Message m)
    {
        if (m.Msg == Native.WM_INPUT)
        {
            try { HandleInput(m.LParam); }
            catch (Exception ex) { Log.Throttled("report", "ERROR", "Bad raw input report: " + ex.Message); } // never let a bad report kill the app
        }
        else if (m.Msg == Native.WM_INPUT_DEVICE_CHANGE)
        {
            if ((int)m.WParam == Native.GIDC_REMOVAL)
            {
                Dev? gone;
                lock (_lock) { _devs.Remove(m.LParam, out gone); _version++; }
                Log.Info(gone != null ? $"Controller unplugged: {gone.State.Key} \"{gone.State.Name}\" after {gone.Reports} reports" : "A controller was unplugged");
            }
            else Log.Info("A controller was plugged in");
        }
    }

    private void HandleInput(IntPtr hRaw)
    {
        uint hdr = (uint)Native.RawInputHeaderSize;
        uint size = 0;
        Native.GetRawInputData(hRaw, Native.RID_INPUT, null, ref size, hdr);
        if (size == 0) return;
        if (_buf == null || _buf.Length < size) _buf = new byte[Math.Max(4096, size * 2)];
        if (Native.GetRawInputData(hRaw, Native.RID_INPUT, _buf, ref size, hdr) != size) return;

        uint type = BitConverter.ToUInt32(_buf, 0);
        if (type != Native.RIM_TYPEHID) return;
        Counted();
        IntPtr hDevice = IntPtr.Size == 8 ? (IntPtr)BitConverter.ToInt64(_buf, 8) : (IntPtr)BitConverter.ToInt32(_buf, 8);

        Dev? dev;
        lock (_lock) _devs.TryGetValue(hDevice, out dev);
        if (dev == null)
        {
            dev = Describe(hDevice);
            if (dev == null) { Log.Throttled("describe" + hDevice, "WARN ", "Could not read the description of a controller"); return; }
            lock (_lock) _devs[hDevice] = dev;
            Log.Info($"Controller found: {dev.State.Key} \"{dev.State.Name}\", {(Filter == null || Filter(dev.State.Key) ? "used" : "ignored (not a MOZA device)")}, " +
                     $"{dev.Values.Count(v => !v.IsHat)} axes, {dev.ButtonPages.Count} button pages, hat {dev.State.HasHat}");
        }

        int off = (int)hdr;
        uint sizeHid = BitConverter.ToUInt32(_buf, off);
        uint count = BitConverter.ToUInt32(_buf, off + 4);
        int dataOff = off + 8;
        if (sizeHid == 0) return;

        var handle = GCHandle.Alloc(_buf, GCHandleType.Pinned);
        try
        {
            IntPtr basePtr = handle.AddrOfPinnedObject();
            for (int i = 0; i < count; i++)
            {
                IntPtr report = basePtr + dataOff + (int)(i * sizeHid);
                ParseReport(dev, report, sizeHid);
            }
        }
        finally { handle.Free(); }
    }

    private void ParseReport(Dev dev, IntPtr report, uint len)
    {
        var pressed = new HashSet<string>();
        var axes = new Dictionary<string, double>();
        bool anyButtonsRead = false;

        foreach (var (page, link, max) in dev.ButtonPages)
        {
            var list = new ushort[Math.Max(1, max)];
            uint n = (uint)list.Length;
            int st = Native.HidP_GetUsages(Native.HidP_Input, page, link, list, ref n, dev.Preparsed, report, len);
            if (st != Native.HIDP_STATUS_SUCCESS) continue; // report doesn't contain this page (multi-report devices)
            anyButtonsRead = true;
            for (int i = 0; i < n; i++) pressed.Add($"B{page:X}.{list[i]}");
        }

        var hats = new HashSet<string>();
        bool anyHatRead = false;
        foreach (var vc in dev.Values)
        {
            int st = Native.HidP_GetUsageValue(Native.HidP_Input, vc.Page, vc.Link, vc.Usage, out uint raw, dev.Preparsed, report, len);
            if (st != Native.HIDP_STATUS_SUCCESS) continue;
            long v = raw;
            long min = vc.LogMin, max = vc.LogMax;
            if (min < 0 && vc.Bits is > 0 and < 32)
            {
                long sign = 1L << (vc.Bits - 1);
                if ((v & sign) != 0) v -= 1L << vc.Bits; // sign extend
            }
            if (max <= min) { min = 0; max = vc.Bits is > 0 and < 32 ? (1L << vc.Bits) - 1 : uint.MaxValue; }

            if (vc.IsHat)
            {
                anyHatRead = true;
                long idx = v - min;
                long positions = max - min + 1;
                if (idx >= 0 && idx < positions && positions >= 4)
                {
                    double angle = idx * 360.0 / positions; // 0 = up, clockwise
                    if (angle >= 292.5 || angle <= 67.5) hats.Add(vc.Id + ".U");
                    if (angle >= 22.5 && angle <= 157.5) hats.Add(vc.Id + ".R");
                    if (angle >= 112.5 && angle <= 247.5) hats.Add(vc.Id + ".D");
                    if (angle >= 202.5 && angle <= 337.5) hats.Add(vc.Id + ".L");
                }
            }
            else
            {
                axes[vc.Id] = Math.Clamp((v - min) / (double)(max - min), 0, 1);
            }
        }

        lock (_lock)
        {
            var s = dev.State;
            if (anyButtonsRead) s.Pressed.RemoveWhere(p => p.StartsWith('B'));
            if (anyHatRead) s.Pressed.RemoveWhere(p => p.StartsWith('H'));
            foreach (var p in pressed) s.Pressed.Add(p);
            foreach (var h in hats) s.Pressed.Add(h);
            foreach (var kv in axes) s.Axes[kv.Key] = kv.Value;
            _version++;
            dev.Reports++; dev.LastMs = Environment.TickCount64;
            if (Filter == null || Filter(s.Key)) _lastUsedMs = dev.LastMs;
        }
        InputArrived.Set();
    }

    private void Counted() { System.Threading.Interlocked.Increment(ref _reports); System.Threading.Interlocked.Exchange(ref _lastReportMs, Environment.TickCount64); }

    private static Dev? Describe(IntPtr hDevice)
    {
        // preparsed data
        uint size = 0;
        Native.GetRawInputDeviceInfo(hDevice, Native.RIDI_PREPARSEDDATA, null, ref size);
        if (size == 0) return null;
        var pre = new byte[size];
        if (Native.GetRawInputDeviceInfo(hDevice, Native.RIDI_PREPARSEDDATA, pre, ref size) == unchecked((uint)-1)) return null;

        var caps = new byte[64];
        if (Native.HidP_GetCaps(pre, caps) != Native.HIDP_STATUS_SUCCESS) return null;
        ushort nBtn = BitConverter.ToUInt16(caps, 46);
        ushort nVal = BitConverter.ToUInt16(caps, 48);

        var dev = new Dev { Preparsed = pre };

        // vendor / product
        uint vid = 0, pid = 0;
        size = 0;
        Native.GetRawInputDeviceInfo(hDevice, Native.RIDI_DEVICEINFO, null, ref size);
        if (size >= 24)
        {
            var info = new byte[size];
            BitConverter.GetBytes(size).CopyTo(info, 0); // cbSize
            if (Native.GetRawInputDeviceInfo(hDevice, Native.RIDI_DEVICEINFO, info, ref size) != unchecked((uint)-1))
            {
                vid = BitConverter.ToUInt32(info, 8);
                pid = BitConverter.ToUInt32(info, 12);
            }
        }
        dev.State.Key = $"{vid:X4}:{pid:X4}";
        dev.State.Name = ProductName(hDevice) ?? $"Controller {dev.State.Key}";

        if (nBtn > 0)
        {
            var bc = new byte[72 * nBtn];
            ushort n = nBtn;
            if (Native.HidP_GetButtonCaps(Native.HidP_Input, bc, ref n, pre) == Native.HIDP_STATUS_SUCCESS)
            {
                var seen = new HashSet<(ushort, ushort)>();
                for (int i = 0; i < n; i++)
                {
                    ushort page = BitConverter.ToUInt16(bc, i * 72);
                    ushort link = BitConverter.ToUInt16(bc, i * 72 + 6);
                    if (seen.Add((page, link)))
                    {
                        int max = Native.HidP_MaxUsageListLength(Native.HidP_Input, page, pre);
                        dev.ButtonPages.Add((page, link, Math.Max(max, 1)));
                    }
                }
            }
        }

        if (nVal > 0)
        {
            var vcb = new byte[72 * nVal];
            ushort n = nVal;
            if (Native.HidP_GetValueCaps(Native.HidP_Input, vcb, ref n, pre) == Native.HIDP_STATUS_SUCCESS)
            {
                var dupes = new Dictionary<string, int>();
                for (int i = 0; i < n; i++)
                {
                    int o = i * 72;
                    ushort page = BitConverter.ToUInt16(vcb, o);
                    ushort link = BitConverter.ToUInt16(vcb, o + 6);
                    bool isRange = vcb[o + 12] != 0;
                    ushort bits = BitConverter.ToUInt16(vcb, o + 18);
                    ushort reportCount = BitConverter.ToUInt16(vcb, o + 20);
                    int logMin = BitConverter.ToInt32(vcb, o + 40);
                    int logMax = BitConverter.ToInt32(vcb, o + 44);
                    ushort uMin = BitConverter.ToUInt16(vcb, o + 56);
                    ushort uMax = isRange ? BitConverter.ToUInt16(vcb, o + 58) : uMin;
                    if (reportCount > 1 && !isRange) continue; // array values (vendor data), skip
                    if (page != 1 && page != 2) continue;      // only generic desktop + simulation controls
                    for (int u = uMin; u <= uMax && u - uMin < 64; u++)
                    {
                        string baseId = $"{page:X}.{u:X}";
                        dupes.TryGetValue(baseId, out int k);
                        dupes[baseId] = k + 1;
                        bool hat = page == 1 && u == 0x39;
                        var cap = new ValueCap
                        {
                            Page = page, Usage = (ushort)u, Link = link, LogMin = logMin, LogMax = logMax, Bits = bits,
                            IsHat = hat, Id = (hat ? "H" : "A") + baseId + "." + k,
                            Label = UsageName(page, (ushort)u) + (k > 0 ? $" #{k + 1}" : "")
                        };
                        dev.Values.Add(cap);
                        if (hat) dev.State.HasHat = true;
                        if (!hat) dev.State.AxisNames[cap.Id] = cap.Label;
                    }
                }
            }
        }
        return dev;
    }

    private static string? ProductName(IntPtr hDevice)
    {
        try
        {
            uint size = 0;
            Native.GetRawInputDeviceInfo(hDevice, Native.RIDI_DEVICENAME, null, ref size);
            if (size == 0) return null;
            var b = new byte[size * 2 + 2];
            Native.GetRawInputDeviceInfo(hDevice, Native.RIDI_DEVICENAME, b, ref size);
            string path = Encoding.Unicode.GetString(b).TrimEnd('\0');
            IntPtr h = Native.CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h == IntPtr.Zero || h == new IntPtr(-1)) return null;
            try
            {
                var sb = new StringBuilder(256);
                return Native.HidD_GetProductString(h, sb, sb.Capacity * 2) ? sb.ToString().Trim() : null;
            }
            finally { Native.CloseHandle(h); }
        }
        catch { return null; }
    }

    public static string UsageName(ushort page, ushort u) => (page, u) switch
    {
        (1, 0x30) => "X axis", (1, 0x31) => "Y axis", (1, 0x32) => "Z axis",
        (1, 0x33) => "X rotation", (1, 0x34) => "Y rotation", (1, 0x35) => "Z rotation",
        (1, 0x36) => "Slider", (1, 0x37) => "Dial", (1, 0x38) => "Wheel", (1, 0x39) => "Hat",
        (2, 0xBA) => "Rudder", (2, 0xBB) => "Throttle", (2, 0xC4) => "Accelerator",
        (2, 0xC5) => "Brake", (2, 0xC6) => "Clutch", (2, 0xC8) => "Steering",
        _ => $"Axis {page:X}/{u:X}"
    };

    /// <summary>Human label for a control id like "B9.5", "A1.30.0", "H1.39.0.U".</summary>
    public static string ControlLabel(string id, DeviceState? dev = null)
    {
        if (id.StartsWith('B'))
        {
            var parts = id[1..].Split('.');
            return parts.Length == 2 && parts[0] == "9" ? $"Button {parts[1]}" : $"Button {id[1..]}";
        }
        if (id.StartsWith('H'))
        {
            string dir = id[^1..] switch { "U" => "up", "D" => "down", "L" => "left", "R" => "right", _ => "?" };
            return $"D-pad {dir}";
        }
        if (dev != null && dev.AxisNames.TryGetValue(id, out var n)) return n;
        var p = id[1..].Split('.');
        if (p.Length >= 2 && ushort.TryParse(p[0], System.Globalization.NumberStyles.HexNumber, null, out var pg)
            && ushort.TryParse(p[1], System.Globalization.NumberStyles.HexNumber, null, out var us))
            return UsageName(pg, us);
        return id;
    }

    public void Dispose()
    {
        var w = _win;
        if (w != null && w.Handle != IntPtr.Zero) PostMessage(w.Handle, WM_APP_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread?.Join(500);
    }
}
