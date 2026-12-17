using System.Reflection;
using System.Text.Json;

namespace NgernKao;

static class AppInfo
{
    public const string Name = "NgernKao";
    public const string ThaiName = "เงินเข้า";

    // "0.1.0" from <Version> in NgernKao.csproj (the release tag sets it).
    public static readonly string Version = (Assembly.GetExecutingAssembly()
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0").Split('+')[0];

    public static string Title => ThaiName + " (" + Name + ") " + Version;
}

// The settings of this Windows user, in %APPDATA%\NgernKao\config.json (or
// the file named by NGERNKAO_CONFIG). Nothing about a shop is built into the
// program: every shop enters its own accounts and folders here.
public sealed class Config
{
    // An example only, shown in the empty box. Express is usually installed
    // on a Windows PC or a Windows share (\\SERVER\EXPRESS\DATA\COMPANY69).
    public const string ExampleExpressFolder = @"C:\EXPRESS\DATA\COMPANY69";

    public List<Account> Accounts { get; set; } = [];
    // The account chosen first in the confirm window (index in Accounts).
    public int DefaultAccount { get; set; }
    // The company folder of Express's data (or the folder above several):
    // only for the items shown beside the QR. "" = QR only.
    public string ExpressFolder { get; set; } = "";
    public bool ShowItems { get; set; } = true;
    // The QR full screen on an extra screen facing the customer (Windows set
    // to Extend). CustomerScreenId: that screen's DeviceName, "" = any extra one.
    public bool CustomerScreen { get; set; }
    public string CustomerScreenId { get; set; } = "";
    // A tablet on the shop's Wi-Fi as the customer screen (TabletServer):
    // the page answers only to the key in its link.
    public bool Tablet { get; set; }
    public int TabletPort { get; set; } = DefaultTabletPort;
    public string TabletKey { get; set; } = "";
    // The slip printer (a Windows printer, e.g. an 80 mm thermal printer):
    // "" = no printing. PaperWidth: 80 or 58 (mm). SlipFooter: a last line.
    public string PrinterName { get; set; } = "";
    public int PaperWidth { get; set; } = 80;
    public string SlipFooter { get; set; } = "";

    public const int DefaultTabletPort = 8765;

    internal static string FilePath =>
        Environment.GetEnvironmentVariable("NGERNKAO_CONFIG") is { Length: > 0 } p
            ? p
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name, "config.json");

    public bool IsSet => Accounts.Count > 0;

    public static Config Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var c = JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath)) ?? new Config();
                c.Accounts.RemoveAll(a => a == null || !PromptPay.TryNormalize(a.PromptPayId, out _, out _, out _));
                if (c.DefaultAccount < 0 || c.DefaultAccount >= c.Accounts.Count) c.DefaultAccount = 0;
                if (c.TabletPort is < 1024 or > 65535) c.TabletPort = DefaultTabletPort;
                if (c.PaperWidth != 58) c.PaperWidth = 80;
                return c;
            }
        }
        catch (Exception e) { Log.Write("config.json not read: " + e.Message); }
        return new Config();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, FilePath, overwrite: true);
    }
}
