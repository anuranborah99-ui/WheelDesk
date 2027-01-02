using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Automation;

namespace WheelDesk;

/// <summary>Full paths for Windows' own programs, so a file with the same name elsewhere is never started.</summary>
internal static class Shell
{
    public static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
}

/// <summary>For the build machine: the UI Automation calls console navigation needs, in the published exe.</summary>
internal static class SelfTest
{
    public static int Run(string file)
    {
        var lines = new List<string>(); int bad = 0;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => File.AppendAllText(file, "CRASH " + e.ExceptionObject + "\r\n");
        void Test(string what, Func<bool> f)
        {
            bool ok = false;
            try { ok = f(); } catch (Exception ex) { lines.Add(ex.ToString()); }
            lines.Add($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) bad++;
        }
        Test("finds windows with a cached request", () =>
        {
            var c = new CacheRequest(); c.Add(AutomationElement.BoundingRectangleProperty); c.Add(AutomationElement.NameProperty);
            using (c.Activate())
            {
                var all = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition);
                lines.Add(all.Count + " windows");
                foreach (AutomationElement e in all) lines.Add($"  {e.Cached.Name} {(System.Windows.Rect)e.GetCachedPropertyValue(AutomationElement.BoundingRectangleProperty)}");
                return all.Count > 0;
            }
        });
        Test("listens for focus", () =>
        {
            AutomationFocusChangedEventHandler h = (_, _) => { };
            Automation.AddAutomationFocusChangedEventHandler(h); System.Threading.Thread.Sleep(1500); Automation.RemoveAutomationFocusChangedEventHandler(h);
            return true;
        });
        lines.Add("native library folders: " + AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES"));
        File.WriteAllLines(file, lines);
        return bad;
    }
}
