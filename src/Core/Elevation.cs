using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace WheelDesk;

/// <summary>
/// Running as administrator. Windows blocks a normal app from sending input to apps that run as administrator
/// (Task Manager, installers, some games' launchers), so WheelDesk can run elevated itself. Starting elevated at
/// sign-in uses a scheduled task with "highest privileges", which Windows starts without a UAC prompt.
/// </summary>
public static class Elevation
{
    public const string TaskName = "WheelDesk (administrator)";
    public static bool IsElevated => Foreground.SelfElevated;

    // The task starts WheelDesk with full rights and no prompt. The exe it starts must therefore sit where only an
    // administrator can change it: with the copy in the user's own folder, any program could swap the file and be
    // started as administrator. So the task has a copy of its own in Program Files.
    public static readonly string SafeDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WheelDesk");
    public static readonly string SafeExe = Path.Combine(SafeDir, "WheelDesk.exe");
    public static bool IsSafeCopy => string.Equals(Environment.ProcessPath, SafeExe, StringComparison.OrdinalIgnoreCase);
    private const string UserKey = @"Software\WheelDesk";

    /// <summary>The copy that updates go to. "Start with Windows" and updates use this one, never the one in Program Files.</summary>
    public static string UserCopy
    {
        get
        {
            if (!IsSafeCopy) return Environment.ProcessPath!;
            using var k = Registry.CurrentUser.OpenSubKey(UserKey);
            return k?.GetValue("UserCopy") is string s && File.Exists(s) ? s : Environment.ProcessPath!;
        }
    }

    private static string Schtasks => Path.Combine(Environment.SystemDirectory, "schtasks.exe");

    private static int RunHidden(string exe, string args)
    {
        // nothing is redirected: an unread pipe could fill up and block the tool
        using var p = Process.Start(new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false });
        return p != null && p.WaitForExit(15000) ? p.ExitCode : -1;
    }

    /// <summary>Is the sign-in task there?</summary>
    public static bool TaskInstalled()
    {
        try { return RunHidden(Schtasks, $"/Query /TN \"{TaskName}\"") == 0; }
        catch (Exception ex) { Log.Warn("Couldn't look for the sign-in task: " + ex.Message); return false; }
    }

    /// <summary>Creates or removes the sign-in task. Shows one UAC prompt unless WheelDesk already runs as admin.</summary>
    /// <returns>false if the user said no to the prompt or it failed.</returns>
    public static bool SetTask(bool on)
    {
        if (on && !IsSafeCopy)
            using (var k = Registry.CurrentUser.CreateSubKey(UserKey)) k.SetValue("UserCopy", Environment.ProcessPath!);
        string user = $"{Environment.UserDomainName}\\{Environment.UserName}";
        if (IsElevated) return Setup(on ? "on" : "off", user) == 0;
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"{SetupArg} {(on ? "on" : "off")} \"{user}\"")
            { UseShellExecute = true, Verb = "runas" });
            return p != null && p.WaitForExit(60000) && p.ExitCode == 0;
        }
        catch (Win32Exception) { return false; } // UAC prompt cancelled
    }

    public const string SetupArg = "--admin-setup";

    /// <summary>The part that needs administrator rights. "remove" is used by the uninstaller.</summary>
    public static int Setup(string what, string user)
    {
        try
        {
            if (!IsElevated) return 5;
            if (what == "on")
            {
                CopyToSafeDir();
                string xml = Path.Combine(SafeDir, "task.xml"); // not in %TEMP%: other programs could change it there
                File.WriteAllText(xml, TaskXml(user), Encoding.Unicode);
                try { return RunHidden(Schtasks, $"/Create /TN \"{TaskName}\" /XML \"{xml}\" /F"); }
                finally { File.Delete(xml); }
            }
            int code = TaskInstalled() ? RunHidden(Schtasks, $"/Delete /TN \"{TaskName}\" /F") : 0;
            if (what == "remove")
            {
                try { using var ev = EventWaitHandle.OpenExisting(Program.ExitEventName); ev.Set(); } catch (WaitHandleCannotBeOpenedException) { }
            }
            string lib = NativeLibs.Folder(true);
            for (int i = 0; i < (what == "remove" ? 20 : 1) && (File.Exists(SafeExe) || Directory.Exists(lib)); i++)
                try { File.Delete(SafeExe); if (Directory.Exists(lib)) Directory.Delete(lib, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(500); } // still running: harmless, stays
            if (Directory.Exists(SafeDir) && Directory.GetFileSystemEntries(SafeDir).Length == 0) Directory.Delete(SafeDir);
            return code;
        }
        catch (Exception ex) { Log.Error("Administrator setup failed", ex); Log.Flush(); return 1; }
    }

    private static void CopyToSafeDir()
    {
        if (IsSafeCopy) return;
        Directory.CreateDirectory(SafeDir);
        string fresh = SafeExe + ".new";
        File.Copy(Environment.ProcessPath!, fresh, true);
        for (int i = 0; ; i++)
            try { File.Move(fresh, SafeExe, true); return; }
            catch (Exception ex) when (i < 20 && (ex is IOException || ex is UnauthorizedAccessException)) { Thread.Sleep(250); } // the old copy is still closing
    }

    /// <summary>
    /// After an update, or coming from 1.6.1 and older: when this copy runs as administrator and the sign-in task
    /// exists, the protected copy and the task are brought up to date.
    /// </summary>
    public static void RefreshSafeCopy()
    {
        if (!IsElevated || IsSafeCopy || !TaskInstalled()) return;
        Log.Info(SetTask(true) ? "The administrator copy in Program Files is up to date" : "Couldn't update the administrator copy");
    }

    /// <summary>A user copy newer than the one the task starts: an update that still needs the administrator's OK.</summary>
    public static bool UpdateWaiting(out string version)
    {
        string user = UserCopy; version = "";
        if (!File.Exists(SafeExe) || string.Equals(user, SafeExe, StringComparison.OrdinalIgnoreCase)) return false;
        Version a = VersionOf(user), b = VersionOf(SafeExe);
        version = a.ToString(3);
        return a > b;
    }

    private static Version VersionOf(string file)
    {
        var v = FileVersionInfo.GetVersionInfo(file);
        return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart);
    }

    /// <summary>Starts a new WheelDesk as administrator. The caller exits when this returns true.</summary>
    public static bool RestartElevated()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--restart")
            { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch (Win32Exception) { return false; }
    }

    private static string TaskXml(string account)
    {
        string user = SecurityElement.Escape(account);
        string exe = SecurityElement.Escape(SafeExe);
        return $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo><Description>Starts WheelDesk as administrator when you sign in, so it can control admin apps too.</Description></RegistrationInfo>
  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT3S</Delay></LogonTrigger></Triggers>
  <Principals><Principal id=""Author""><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>false</StartWhenAvailable>
    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>4</Priority>
  </Settings>
  <Actions Context=""Author""><Exec><Command>{exe}</Command><Arguments>--tray</Arguments></Exec></Actions>
</Task>";
    }
}
