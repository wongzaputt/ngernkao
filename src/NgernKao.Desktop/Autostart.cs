using Microsoft.Win32;

namespace NgernKao;

// "เปิดโปรแกรมเองเมื่อเข้า Windows": a value under this Windows user's
// HKCU\...\CurrentVersion\Run pointing at this exe. No admin rights needed.
// Not a Windows service: a service cannot see the cashier's desktop, Express
// or the hotkey.
public static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    static string ExePath => Environment.ProcessPath ?? Application.ExecutablePath;
    static string Command => "\"" + ExePath + "\"";

    public static string Current()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(AppInfo.Name) as string ?? "";
    }

    public static bool IsOn => Current() != "";

    // On, but for another copy of the exe (moved, or a newer download elsewhere).
    public static bool PointsElsewhere => IsOn && !string.Equals(Current(), Command, StringComparison.OrdinalIgnoreCase);

    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(AppInfo.Name, Command);
        else if (k.GetValue(AppInfo.Name) != null) k.DeleteValue(AppInfo.Name);
    }
}
