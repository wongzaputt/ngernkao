using System.Reflection;
using System.Text.Json;

namespace NgernKao;

// Which program this is (NgernKao, NgernKaoClient, NgernKaoServer): each
// sets its name at start, and its settings and log go in its own folder.
public static class AppInfo
{
    public static string Name { get; private set; } = "NgernKao";
    public static string ThaiName { get; private set; } = "เงินเข้า";

    public static void Init(string name, string thaiName)
    {
        Name = name;
        ThaiName = thaiName;
    }

    // From <Version> in the project (the release sets it).
    public static readonly string Version = ((Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly())
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0").Split('+')[0];

    public static string Title => ThaiName + " " + Version;

    // This Windows user's folder: %APPDATA%\<Name> (NGERNKAO_DATA for tests).
    public static string DataDir =>
        Environment.GetEnvironmentVariable("NGERNKAO_DATA") is { Length: > 0 } p
            ? p
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name);

    // The folder every Windows user of this PC shares: %ProgramData%\<Name>.
    // Made writable for all users of the PC, so a second cashier login can
    // write the same log.
    public static string SharedDir
    {
        get
        {
            var d = Environment.GetEnvironmentVariable("NGERNKAO_SHARED") is { Length: > 0 } p
                ? p
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Name);
            if (!Directory.Exists(d))
            {
                Directory.CreateDirectory(d);
                try
                {
                    var info = new DirectoryInfo(d);
                    var acl = info.GetAccessControl();
                    acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
                        new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.AuthenticatedUserSid, null),
                        System.Security.AccessControl.FileSystemRights.Modify,
                        System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
                        System.Security.AccessControl.PropagationFlags.None,
                        System.Security.AccessControl.AccessControlType.Allow));
                    info.SetAccessControl(acl);
                }
                catch (Exception e) { Log.Write("shared folder rights not set: " + e.Message); }
            }
            return d;
        }
    }
}

// The settings of the cashier side that every program has: the Express data
// folder, the extra screen and the slip printer. NgernKao and NgernKaoClient
// add their own to it. In <DataDir>\config.json.
public class LocalSettings
{
    // An example only, shown in the empty box. Express is usually installed
    // on a Windows PC or a Windows share (\\SERVER\EXPRESS\DATA\COMPANY69).
    public const string ExampleExpressFolder = @"C:\EXPRESS\DATA\COMPANY69";

    public string ExpressFolder { get; set; } = "";
    public bool ShowItems { get; set; } = true;
    public bool CustomerScreen { get; set; }
    public string CustomerScreenId { get; set; } = "";
    public string PrinterName { get; set; } = "";
    public int PaperWidth { get; set; } = 80;
    public string SlipFooter { get; set; } = "";
    public string Hotkey { get; set; } = HotkeyWindow.Default;
    public bool CheckUpdates { get; set; } = true;

    public static string FilePath => Path.Combine(AppInfo.DataDir, "config.json");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static T Load<T>() where T : LocalSettings, new()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var c = JsonSerializer.Deserialize<T>(File.ReadAllText(FilePath)) ?? new T();
                if (c.PaperWidth != 58) c.PaperWidth = 80;
                if (!HotkeyWindow.TryParse(c.Hotkey, out _, out _)) c.Hotkey = HotkeyWindow.Default;
                c.Loaded();
                return c;
            }
        }
        catch (Exception e) { Log.Write("config.json not read: " + e.Message); }
        return new T();
    }

    protected virtual void Loaded() { }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, GetType(), Json));
        File.Move(tmp, FilePath, overwrite: true);
    }
}
