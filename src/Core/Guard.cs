using System;
using System.Runtime.InteropServices;

// Every Windows library this program calls is taken from System32, never from the folder the exe is in.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

/// <summary>
/// Stops a file planted next to the exe (in Downloads, say) from being loaded into the program because it has the
/// name of a Windows library. Call Start first thing in Main. Nothing the person does is affected.
/// </summary>
static class Guard
{
    [DllImport("kernel32.dll")] static extern bool SetDefaultDllDirectories(uint flags);
    [DllImport("kernel32.dll")] static extern bool SetProcessMitigationPolicy(int policy, ref uint flags, IntPtr size);

    public static void Start()
    {
        try
        {
            SetDefaultDllDirectories(0x800);                            // LOAD_LIBRARY_SEARCH_SYSTEM32
            uint images = 2 | 4;                                        // none written by low-trust programs; System32 first
            SetProcessMitigationPolicy(10, ref images, (IntPtr)4);      // ProcessImageLoadPolicy
        }
        catch (EntryPointNotFoundException) { }                         // before Windows 10: works as it always did
    }
}
