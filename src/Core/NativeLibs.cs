using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace WheelDesk;

/// <summary>
/// The two native libraries UI Automation needs, kept inside the exe. .NET itself would unpack them, and every other
/// native library, to %TEMP% and also look for Windows' own libraries there first, so a file planted in that folder
/// would be loaded, even when WheelDesk runs as administrator. This puts them in a folder only an
/// administrator can write to when WheelDesk runs as one, and checks them against the exe before loading them.
/// </summary>
internal static class NativeLibs
{
    private static readonly string[] Names = { "PresentationNative_cor3.dll", "vcruntime140_cor3.dll" };

    /// <summary>In Program Files next to the protected copy, or in the user's own folder.</summary>
    public static string Folder(bool elevated) => elevated ? Path.Combine(Elevation.SafeDir, "lib")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WheelDesk", "lib");

    /// <summary>Several of .NET's own libraries use them, some loaded later, and one only while the program closes.</summary>
    public static void Register()
    {
        AppDomain.CurrentDomain.AssemblyLoad += (_, e) => Watch(e.LoadedAssembly);
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) Watch(a);
    }

    private static void Watch(Assembly a)
    {
        string n = a.GetName().Name ?? "";
        if (n is not ("WindowsBase" or "DirectWriteForwarder" or "System.Printing") && !n.StartsWith("UIAutomation", StringComparison.Ordinal) && !n.StartsWith("Presentation", StringComparison.Ordinal)) return;
        try
        {
            NativeLibrary.SetDllImportResolver(a, (name, _, _) =>
                Names.FirstOrDefault(x => x.Equals(name, StringComparison.OrdinalIgnoreCase) || Path.GetFileNameWithoutExtension(x).Equals(name, StringComparison.OrdinalIgnoreCase)) is string x ? Load(x) : IntPtr.Zero);
        }
        catch (InvalidOperationException) { } // already has it
    }

    private static IntPtr Load(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new DllNotFoundException(name + " is missing from the exe");
        var want = new byte[s.Length]; s.ReadExactly(want);
        string dir = Path.Combine(Folder(Elevation.IsElevated), Environment.Version.ToString()), file = Path.Combine(dir, name); // a new .NET brings a new file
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
