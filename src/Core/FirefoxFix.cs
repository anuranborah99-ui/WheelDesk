using System;

namespace WheelDesk;

/// <summary>Turns on Firefox's accessibility (UI Automation) so console navigation can see web page elements.</summary>
public static class FirefoxFix
{
    public static int Apply()
    {
        string root = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mozilla", "Firefox", "Profiles");
        if (!System.IO.Directory.Exists(root)) return 0;
        int n = 0;
        foreach (var dir in System.IO.Directory.GetDirectories(root))
        {
            if (!System.IO.File.Exists(System.IO.Path.Combine(dir, "prefs.js"))) continue;
            string userJs = System.IO.Path.Combine(dir, "user.js");
            var lines = System.IO.File.Exists(userJs) ? new System.Collections.Generic.List<string>(System.IO.File.ReadAllLines(userJs)) : new();
            lines.RemoveAll(l => l.Contains("\"accessibility.force_disabled\"") || l.Contains("\"accessibility.uia.enable\""));
            lines.Add("// added by WheelDesk: lets console navigation see web page buttons and links");
            lines.Add("user_pref(\"accessibility.force_disabled\", 0);");
            lines.Add("user_pref(\"accessibility.uia.enable\", 1);");
            System.IO.File.WriteAllLines(userJs, lines);
            n++;
        }
        return n;
    }
}
