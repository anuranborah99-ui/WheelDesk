using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace WheelDesk;

/// <summary>
/// The one native library UI Automation needs, kept inside the exe. .NET itself would unpack it, and every other
/// native library, to %TEMP% and also look for Windows' own libraries there first, so a file planted in that folder
/// would be loaded, even when WheelDesk runs as administrator. This puts the library in a folder only an
/// administrator can write to when WheelDesk runs as one, and checks it against the exe before loading it.
/// </summary>
internal static class NativeLibs
{
    private const string Name = "PresentationNative_cor3.dll";

    /// <summary>In Program Files next to the protected copy, or in the user's own folder.</summary>
    public static string Folder(bool elevated) => elevated ? Path.Combine(Elevation.SafeDir, "lib")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WheelDesk", "lib");

    /// <summary>Several of .NET's UI Automation libraries use it, some of them loaded later.</summary>
    public static void Register()
    {
        AppDomain.CurrentDomain.AssemblyLoad += (_, e) => Watch(e.LoadedAssembly);
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) Watch(a);
    }

    private static void Watch(Assembly a)
    {
        string n = a.GetName().Name ?? "";
        if (n != "WindowsBase" && !n.StartsWith("UIAutomation", StringComparison.Ordinal)) return;
        try { NativeLibrary.SetDllImportResolver(a, (name, _, _) => name.StartsWith("PresentationNative", StringComparison.OrdinalIgnoreCase) ? Load() : IntPtr.Zero); }
        catch (InvalidOperationException) { } // already has it
    }

    private static IntPtr Load()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Name) ?? throw new DllNotFoundException(Name + " is missing from the exe");
        var want = new byte[s.Length]; s.ReadExactly(want);
        string dir = Path.Combine(Folder(Elevation.IsElevated), Environment.Version.ToString()), file = Path.Combine(dir, Name); // a new .NET brings a new file
        if (!Same(file, want))
        {
            Directory.CreateDirectory(dir);
            string fresh = file + "." + Environment.ProcessId;
            File.WriteAllBytes(fresh, want); File.Move(fresh, file, true);
        }
        return NativeLibrary.Load(file);
    }

    private static bool Same(string file, byte[] want)
    {
        try { return File.Exists(file) && File.ReadAllBytes(file).SequenceEqual(want); }
        catch (IOException) { return false; }
    }
}
