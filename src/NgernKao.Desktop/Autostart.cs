using Microsoft.Win32;

namespace NgernKao;

// "เปิดโปรแกรมเองเมื่อเข้า Windows" is set by the installer (NgernKao-Setup),
// for every Windows user of the PC (HKLM\...\Run). Versions before 0.4 set it
// per user (HKCU\...\Run) for an exe put anywhere: that old entry is removed
// at start, so the old copy is not started any more.
public static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void RemoveOldUserEntry()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (k?.GetValue(AppInfo.Name) is string old)
            {
                k.DeleteValue(AppInfo.Name);
                Log.Write("removed the old start-with-Windows entry of this user: " + old);
            }
        }
        catch (Exception e) { Log.Write("old start-with-Windows entry not removed: " + e.Message); }
    }

    // As the installer set it: on for this PC.
    public static bool IsOn
    {
        get
        {
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(RunKey);
                return k?.GetValue(AppInfo.Name) != null;
            }
            catch { return false; }
        }
    }
}
