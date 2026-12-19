using System.Text;

namespace NgernKao;

// ngernkao.log beside config.json: one line per step of each hotkey press, so
// a press that "showed nothing" can be traced afterwards. What happened and
// how long it took; no PromptPay IDs. Kept under 512 KB (the older half goes
// to <name>.old.log).
public static class Log
{
    const long MaxBytes = 512 * 1024;
    static readonly object gate = new();

    // Another folder than DataDir (the server running as a Windows service writes in its data folder).
    public static string? Folder { get; set; }

    public static string FilePath => Path.Combine(Folder ?? AppInfo.DataDir, AppInfo.Name.ToLowerInvariant() + ".log");

    public static void Write(string line)
    {
        try
        {
            lock (gate)
            {
                var f = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(f)!);
                if (File.Exists(f) && new FileInfo(f).Length > MaxBytes)
                    File.Move(f, Path.Combine(Path.GetDirectoryName(f)!, Path.GetFileNameWithoutExtension(f) + ".old.log"), overwrite: true);
                File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + line.Replace("\r", " ").Replace("\n", " / ") + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch { } // a log must never stop a QR
    }

    // The window in front: its process and title.
    public static string Foreground()
    {
        var h = Native.GetForegroundWindow();
        if (h == IntPtr.Zero) return "none";
        Native.GetWindowThreadProcessId(h, out var pid);
        string name;
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); name = p.ProcessName; } catch { name = "?"; }
        var sb = new StringBuilder(80);
        Native.GetWindowText(h, sb, sb.Capacity);
        return name + " \"" + sb.ToString().Trim() + "\"";
    }
}
