using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;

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

    /// <summary>Is the sign-in task there?</summary>
    public static bool TaskInstalled()
    {
        try
        {
            var p = Process.Start(new ProcessStartInfo("schtasks.exe", $"/Query /TN \"{TaskName}\"")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
            if (p == null) return false;
            p.WaitForExit(4000);
            return p.HasExited && p.ExitCode == 0;
        }
        catch { return false; }
    }

    /// <summary>Creates or removes the sign-in task. Shows one UAC prompt unless WheelDesk already runs as admin.</summary>
    /// <returns>false if the user said no to the prompt or it failed.</returns>
    public static bool SetTask(bool on)
    {
        string args;
        string? xmlPath = null;
        if (on)
        {
            xmlPath = Path.Combine(Path.GetTempPath(), "WheelDesk-task.xml");
            File.WriteAllText(xmlPath, TaskXml(), Encoding.Unicode);
            args = $"/Create /TN \"{TaskName}\" /XML \"{xmlPath}\" /F";
        }
        else args = $"/Delete /TN \"{TaskName}\" /F";
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", args) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
            if (!IsElevated) psi.Verb = "runas";
            var p = Process.Start(psi);
            if (p == null) return false;
            p.WaitForExit(15000);
            return p.HasExited && p.ExitCode == 0;
        }
        catch (Win32Exception) { return false; } // UAC prompt cancelled
        finally { try { if (xmlPath != null) File.Delete(xmlPath); } catch { } }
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

    private static string TaskXml()
    {
        string user = SecurityElement.Escape($"{Environment.UserDomainName}\\{Environment.UserName}");
        string exe = SecurityElement.Escape(Environment.ProcessPath!);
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
