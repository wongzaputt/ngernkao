using System.ServiceProcess;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace NgernKao.Server;

// NgernKaoServer on the owner's PC. Installed by Setup it runs twice:
//  NgernKaoServer.exe --service   the Windows service "NgernKaoServer": the
//                                 web part (ServerApp), from the moment
//                                 Windows starts, before anyone logs in
//  NgernKaoServer.exe             the tray icon of whoever logs in: the
//                                 service's state and a menu to open the
//                                 owner's pages
// With no service installed (an exe copied by hand), the tray icon runs the
// web part itself, as versions before 0.5 did.
static class Program
{
    public const string ServiceName = "NgernKaoServer";

    [STAThread]
    static void Main(string[] args)
    {
        AppInfo.Init("NgernKaoServer", "เงินเข้า (เครื่องเจ้าของ)");
        if (args.Contains("--service")) { RunService(); return; }
        using var single = new Mutex(true, @"Local\NgernKaoServer", out var first);
        ApplicationConfiguration.Initialize();
        if (!first) { OpenAdmin(Port); return; } // already running: open its page
        Autostart.RemoveOldUserEntry(); // before 0.4: a per-user entry for an exe put anywhere
        Application.Run(new TrayApp());
    }

    // %ProgramData%\NgernKaoServer: the accounts, the cashier PCs and the log.
    public static string DataFolder =>
        Environment.GetEnvironmentVariable("NGERNKAO_SERVER_DATA") is { Length: > 0 } p
            ? p
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NgernKaoServer");

    public static int Port
    {
        get
        {
            try { return Store.Peek(DataFolder).Settings.Port; }
            catch { return Store.DefaultPort; }
        }
    }

    static WebApplication Web(Action<WebApplicationBuilder>? configure = null) =>
        ServerApp.Build(new ServerOptions
        {
            DataFolder = DataFolder, Urls = "http://0.0.0.0:" + Port, QrSvg = Ui.QrSvg, ReadQr = QrReader.Read, Version = AppInfo.Version, Configure = configure,
        });

    // As a Windows service (LocalSystem): its log in <data folder>\logs.
    static void RunService()
    {
        Log.Folder = Path.Combine(DataFolder, "logs");
        try
        {
            Directory.CreateDirectory(DataFolder);
            var app = Web(b => b.Services.AddWindowsService(o => o.ServiceName = ServiceName));
            Log.Write("service starting " + AppInfo.Version + " on port " + Port);
            app.Run();
            Log.Write("service stopped");
        }
        catch (Exception e)
        {
            // Windows starts it again (Setup sets the service to restart on failure).
            Log.Write("service failed: " + e.GetType().Name + " " + e.Message);
            Environment.Exit(1);
        }
    }

    // null: the service is not installed.
    public static ServiceControllerStatus? ServiceStatus()
    {
        try
        {
            using var s = new ServiceController(ServiceName);
            return s.Status;
        }
        catch (InvalidOperationException) { return null; }
        catch (Exception) { return ServiceControllerStatus.Stopped; }
    }

    // Stops and starts the service, as administrator (Windows asks).
    public static void RestartService()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c net stop " + ServiceName + " & net start " + ServiceName)
            { Verb = "runas", UseShellExecute = true, WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception) { } // the owner said no
        catch (Exception e) { Ui.Message("เริ่มบริการใหม่ไม่ได้: " + e.Message); }
    }

    public static void OpenAdmin(int port)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("http://localhost:" + port + "/admin") { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) { Ui.Message("เปิดเบราว์เซอร์ไม่ได้: " + e.Message + "\nเปิดเองที่ http://localhost:" + port + "/admin"); }
    }
}

sealed class TrayApp : ApplicationContext
{
    static readonly Color Blue = Color.FromArgb(21, 94, 117), Gray = Color.FromArgb(120, 120, 120);

    readonly NotifyIcon tray;
    readonly WebApplication? web;      // only without the service
    readonly bool service;
    readonly ToolStripMenuItem stateItem, publicItem;
    readonly System.Windows.Forms.Timer poll;
    readonly UpdateNotifier updates;
    readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(4) };
    readonly Icon okIcon = TrayKit.MakeIcon(Blue), downIcon = TrayKit.MakeIcon(Gray);
    bool? answering;
    bool askedPin, polling;
    DateTime lastSync = DateTime.MinValue;
    string lastSyncProblem = "";

    public TrayApp()
    {
        Directory.CreateDirectory(Program.DataFolder);
        service = Program.ServiceStatus() != null;
        int port = Program.Port;

        var menu = new ContextMenuStrip();
        stateItem = new ToolStripMenuItem("กำลังตรวจ...") { Enabled = false };
        menu.Items.Add(stateItem);
        menu.Items.Add("เปิดหน้าผู้ดูแล", null, (_, _) => Program.OpenAdmin(Program.Port));
        if (service) menu.Items.Add("เริ่มบริการใหม่ (ต้องใช้สิทธิ์ administrator)...", null, (_, _) => Program.RestartService());
        publicItem = new ToolStripMenuItem("⚠ เครือข่ายเป็น Public ใน Windows — เปิดตั้งค่าเครือข่าย", null, (_, _) => Firewall.OpenNetworkSettings())
        { Visible = false, ToolTipText = "กฎ Firewall ของเงินเข้ารับเครื่องในวงแลนเดียวกันได้ทุกแบบเครือข่าย ถ้าเครื่องแคชเชียร์ยังต่อไม่ได้ ให้กด \"อนุญาตใน Windows Firewall\" หรือเปลี่ยนเครือข่ายเป็น Private" };
        menu.Items.Add(publicItem);
        menu.Items.Add("อนุญาตใน Windows Firewall (เครื่องในวงแลน)...", null, (_, _) => Firewall.Allow(null, Program.Port, "NgernKaoServer"));
        menu.Items.Add("เปิดโฟลเดอร์ข้อมูล", null, (_, _) => { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + Program.DataFolder + "\"")?.Dispose(); } catch { } });
        menu.Items.Add(new ToolStripSeparator());
        if (service)
            menu.Items.Add("ปิดไอคอนนี้ (บริการยังทำงานต่อ)", null, (_, _) => ExitThread());
        else
            menu.Items.Add("ออกจากโปรแกรม (เครื่องแคชเชียร์จะสร้าง QR ไม่ได้)", null, (_, _) =>
            {
                if (MessageBox.Show("ปิด NgernKaoServer?\nเครื่องแคชเชียร์ทุกเครื่องจะสร้าง QR ไม่ได้จนกว่าจะเปิดใหม่", AppInfo.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                    ExitThread();
            });
        tray = new NotifyIcon { Icon = okIcon, Text = "เงินเข้า เครื่องเจ้าของ " + AppInfo.Version, ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => Program.OpenAdmin(Program.Port);
        updates = new UpdateNotifier(tray, () => { try { return Store.Peek(Program.DataFolder).Settings.CheckUpdates; } catch { return true; } });

        if (!service)
        {
            try
            {
                web = ServerApp.Build(new ServerOptions { DataFolder = Program.DataFolder, Urls = "http://0.0.0.0:" + port, QrSvg = Ui.QrSvg, ReadQr = QrReader.Read, Version = AppInfo.Version });
                web.StartAsync().GetAwaiter().GetResult();
                Log.Write("server started in the tray " + AppInfo.Version + " on port " + port);
            }
            catch (Exception e)
            {
                Log.Write("server not started: " + e.Message);
                Ui.Message("เปิด NgernKaoServer ที่พอร์ต " + port + " ไม่ได้: " + e.Message + "\nอาจมีโปรแกรมอื่นใช้พอร์ตนี้อยู่");
                tray.Visible = false;
                Environment.Exit(1);
            }
        }
        else Log.Write("tray started " + AppInfo.Version + " beside the service");

        poll = new System.Windows.Forms.Timer { Interval = 2000 };
        poll.Tick += async (_, _) => { poll.Interval = 15000; await Poll(); };
        poll.Start();
    }

    // Does the server answer? The icon, its tip and the first line of the menu say so.
    async Task Poll()
    {
        if (polling) return;
        polling = true;
        try
        {
            int port = Program.Port;
            bool ok = false, setup = false;
            try
            {
                var j = System.Text.Json.Nodes.JsonNode.Parse(await http.GetStringAsync("http://localhost:" + port + "/admin/api/state"));
                ok = true;
                setup = j?["setup"]?.GetValue<bool>() == true;
            }
            catch { }
            var status = service ? Program.ServiceStatus() : null;
            string text = ok ? "✓ ทำงานอยู่ พอร์ต " + port + (service ? " (บริการของ Windows)" : "")
                        : service && status != System.ServiceProcess.ServiceControllerStatus.Running ? "✗ บริการหยุดอยู่ — คลิกเริ่มบริการใหม่"
                        : "✗ ไม่ตอบที่พอร์ต " + port;
            stateItem.Text = text;
            var tip = "เงินเข้า เครื่องเจ้าของ " + AppInfo.Version + " · " + (ok ? "ทำงานอยู่ พอร์ต " + port : "หยุดทำงาน");
            tray.Text = tip.Length > 63 ? tip[..63] : tip;
            tray.Icon = ok ? okIcon : downIcon;
            if (answering == true && !ok)
                tray.ShowBalloonTip(15000, AppInfo.ThaiName, "NgernKaoServer หยุดทำงาน — เครื่องแคชเชียร์สร้าง QR ไม่ได้\nคลิกขวาที่ไอคอน → เริ่มบริการใหม่", ToolTipIcon.Error);
            else if (answering == null && ok)
            {
                if (setup && !askedPin)
                {
                    askedPin = true;
                    tray.ShowBalloonTip(10000, AppInfo.ThaiName, "เริ่มใช้งาน: เปิดหน้าผู้ดูแลเพื่อตั้ง PIN และเพิ่มบัญชีรับเงิน", ToolTipIcon.Info);
                    Program.OpenAdmin(port);
                }
                else tray.ShowBalloonTip(3000, AppInfo.ThaiName, "ทำงานอยู่ที่พอร์ต " + port + " — ดับเบิลคลิกไอคอนเพื่อเปิดหน้าผู้ดูแล", ToolTipIcon.Info);
            }
            answering = ok;
            publicItem.Visible = Firewall.OnPublicNetwork();
            if (service && ok) await SyncBackups(port);
        }
        finally { polling = false; }
    }

    // The service runs as Windows itself, which a share on another PC or a
    // NAS usually refuses: the backups are copied here, as the owner. Asked
    // by the service every 15 seconds; copied when it asks (the owner pressed
    // "save and test" or "back up now") and every 10 minutes otherwise.
    async Task SyncBackups(int port)
    {
        string dest;
        bool now;
        try
        {
            var j = System.Text.Json.Nodes.JsonNode.Parse(await http.GetStringAsync("http://localhost:" + port + "/admin/tray/backup"));
            dest = j?["dest"]?.GetValue<string>() ?? "";
            now = j?["now"]?.GetValue<bool>() == true;
        }
        catch { return; }
        // A folder on this PC is copied by the service itself; the tray icon only does
        // the folders on another PC or a NAS, which the service cannot reach.
        if (!Backup.IsShare(dest) || (!now && DateTime.Now - lastSync < TimeSpan.FromMinutes(10))) return;
        lastSync = DateTime.Now;
        var r = await Task.Run(() => Backup.Sync(Backup.Dir(Program.DataFolder), dest) ?? (now ? Backup.Probe(dest) : null));
        if (r == null) return;
        Log.Write("backup copy: " + r.Message);
        try
        {
            using var body = new StringContent(System.Text.Json.JsonSerializer.Serialize(new { ok = r.Ok, message = r.Message }), System.Text.Encoding.UTF8, "application/json");
            using var req = new HttpRequestMessage(HttpMethod.Post, "http://localhost:" + port + "/admin/tray/backup") { Content = body };
            req.Headers.Add("X-NgernKao", "1");
            (await http.SendAsync(req)).Dispose();
        }
        catch { }
        if (!r.Ok && r.Message != lastSyncProblem)
            tray.ShowBalloonTip(15000, AppInfo.ThaiName, "สำรองข้อมูลไม่สำเร็จ: " + r.Message, ToolTipIcon.Warning);
        lastSyncProblem = r.Ok ? "" : r.Message;
    }

    protected override void ExitThreadCore()
    {
        poll.Stop();
        updates.Dispose();
        try { web?.StopAsync().Wait(3000); } catch { }
        tray.Visible = false;
        tray.Dispose();
        base.ExitThreadCore();
    }
}
