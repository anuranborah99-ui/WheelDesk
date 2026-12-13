using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace WheelDesk;

/// <summary>
/// Local log files you can share when something goes wrong. Nothing is uploaded anywhere.
/// Files: %LOCALAPPDATA%\WheelDesk\logs\WheelDesk-YYYY-MM-DD.log, one per day, 5 MB cap each, 14 days kept.
/// Writing happens on a background thread, so the controller loop never waits for the disk.
/// The last few hundred button presses and events are also kept in memory and written out when
/// a stall is detected or logs are exported.
/// </summary>
public static class Log
{
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WheelDesk", "logs");
    private const long MaxFileBytes = 5 * 1024 * 1024;
    private const int KeepDays = 14;

    private static readonly BlockingCollection<string> Queue = new(new ConcurrentQueue<string>(), 5000);
    private static readonly Thread Writer;
    private static readonly ConcurrentQueue<string> Recent = new();
    private static readonly ConcurrentDictionary<string, (long last, int skipped)> Repeats = new();
    private static int _dropped;

    /// <summary>Also log every button press and pause check (Settings › General › Logs).</summary>
    public static volatile bool Verbose;

    static Log()
    {
        Writer = new Thread(WriteLoop) { IsBackground = true, Name = "WheelDesk log writer", Priority = ThreadPriority.BelowNormal };
        Writer.Start();
    }

    public static void Info(string msg) => Write("INFO ", msg);
    public static void Warn(string msg) => Write("WARN ", msg);
    public static void Debug(string msg) { if (Verbose) Write("DEBUG", msg); }
    public static void Error(string msg, Exception? ex = null) => Write("ERROR", ex == null ? msg : msg + ": " + ex);

    /// <summary>Same message at most once every <paramref name="everyMs"/>; the next one says how many were skipped.</summary>
    public static void Throttled(string key, string level, string msg, int everyMs = 10000)
    {
        long now = Environment.TickCount64;
        var (last, skipped) = Repeats.GetValueOrDefault(key);
        if (last != 0 && now - last < everyMs) { Repeats[key] = (last, skipped + 1); return; }
        Repeats[key] = (now, 0);
        Write(level, skipped > 0 ? $"{msg} (+{skipped} similar)" : msg);
    }

    /// <summary>Remember an input event in memory only (cheap); dumped on stalls and exports.</summary>
    public static void Trace(string what)
    {
        Recent.Enqueue($"{DateTime.Now:HH:mm:ss.fff} {what}");
        while (Recent.Count > 300) Recent.TryDequeue(out _);
        if (Verbose) Write("DEBUG", what);
    }

    public static string RecentEvents() => string.Join(Environment.NewLine, Recent.ToArray());

    private static void Write(string level, string msg)
    {
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} [{Thread.CurrentThread.Name ?? "#" + Environment.CurrentManagedThreadId}] {msg}";
        if (!Queue.TryAdd(line)) Interlocked.Increment(ref _dropped);
    }

    private static string FileFor(DateTime d, int part) =>
        Path.Combine(Dir, part == 0 ? $"WheelDesk-{d:yyyy-MM-dd}.log" : $"WheelDesk-{d:yyyy-MM-dd}-{part}.log");

    private static void WriteLoop()
    {
        try { Directory.CreateDirectory(Dir); Cleanup(); } catch { }
        StreamWriter? w = null; DateTime day = default; int part = 0;
        foreach (var line in Queue.GetConsumingEnumerable())
        {
            try
            {
                if (w == null || DateTime.Now.Date != day || w.BaseStream.Length > MaxFileBytes)
                {
                    w?.Dispose();
                    if (DateTime.Now.Date != day) { day = DateTime.Now.Date; part = 0; }
                    while (File.Exists(FileFor(day, part)) && new FileInfo(FileFor(day, part)).Length > MaxFileBytes) part++;
                    Directory.CreateDirectory(Dir);
                    w = new StreamWriter(new FileStream(FileFor(day, part), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false));
                }
                int dropped = Interlocked.Exchange(ref _dropped, 0);
                if (dropped > 0) w.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} WARN  [log] {dropped} lines dropped (too many at once)");
                w.WriteLine(line);
                if (Queue.Count == 0) w.Flush();
            }
            catch { try { w?.Dispose(); } catch { } w = null; Thread.Sleep(1000); }
        }
    }

    /// <summary>Waits briefly until everything queued is on disk (before exporting or exiting).</summary>
    public static void Flush(int ms = 1500)
    {
        long until = Environment.TickCount64 + ms;
        while (Queue.Count > 0 && Environment.TickCount64 < until) Thread.Sleep(20);
        Thread.Sleep(60);
    }

    private static void Cleanup()
    {
        foreach (var f in Directory.GetFiles(Dir, "WheelDesk-*.log"))
            try { if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-KeepDays)) File.Delete(f); } catch { }
    }

    /// <summary>
    /// Zips the logs, the settings and a fresh diagnostic report onto the Desktop. Returns the zip's path.
    /// </summary>
    public static string Export(string diagnostics)
    {
        Info("Exporting logs");
        Flush();
        string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrEmpty(desk) || !Directory.Exists(desk)) desk = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string zip = Path.Combine(desk, $"WheelDesk-logs-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            if (Directory.Exists(Dir))
                foreach (var f in Directory.GetFiles(Dir, "WheelDesk-*.log").OrderBy(f => f))
                    AddShared(z, f, "logs/" + Path.GetFileName(f));
            if (File.Exists(Settings.FilePath)) AddShared(z, Settings.FilePath, "settings.json");
            AddText(z, "diagnostics.txt", diagnostics);
            AddText(z, "recent-events.txt", RecentEvents());
        }
        return zip;
    }

    private static void AddShared(ZipArchive z, string path, string name)
    {
        try
        {
            // the current log is still open for writing: read it with sharing
            using var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var dst = z.CreateEntry(name, CompressionLevel.Optimal).Open();
            src.CopyTo(dst);
        }
        catch (Exception ex) { AddText(z, name + ".error.txt", ex.Message); }
    }

    private static void AddText(ZipArchive z, string name, string text)
    {
        using var w = new StreamWriter(z.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
        w.Write(text);
    }
}
