using Microsoft.AspNetCore.Builder;

namespace NgernKao.Server;

// NgernKaoServer in the tray of the owner's PC: the web part (ServerApp) on
// the shop's network, and a menu to open the owner's pages.
static class Program
{
    [STAThread]
    static void Main()
    {
        AppInfo.Init("NgernKaoServer", "เงินเข้า (เครื่องเจ้าของ)");
        using var single = new Mutex(true, @"Local\NgernKaoServer", out var first);
        ApplicationConfiguration.Initialize();
        if (!first) { OpenAdmin(new Store(DataFolder).Read(d => d.Settings.Port)); return; } // already running: open its page
        Application.Run(new TrayApp());
    }

    // %ProgramData%\NgernKaoServer: the accounts, the cashier PCs and the log.
    public static string DataFolder =>
        Environment.GetEnvironmentVariable("NGERNKAO_SERVER_DATA") is { Length: > 0 } p
            ? p
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NgernKaoServer");

    public static void OpenAdmin(int port)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("http://localhost:" + port + "/admin") { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) { Ui.Message("เปิดเบราว์เซอร์ไม่ได้: " + e.Message + "\nเปิดเองที่ http://localhost:" + port + "/admin"); }
    }
}

sealed class TrayApp : ApplicationContext
{
    readonly NotifyIcon tray;
    readonly WebApplication? web;
    readonly int port;

    public TrayApp()
    {
        Directory.CreateDirectory(Program.DataFolder);
        var first = new Store(Program.DataFolder);
        port = first.Read(d => d.Settings.Port);
        bool noPin = first.Read(d => d.Settings.AdminHash == "");

        var menu = new ContextMenuStrip();
        menu.Items.Add("เปิดหน้าผู้ดูแล", null, (_, _) => Program.OpenAdmin(port));
        menu.Items.Add("อนุญาตใน Windows Firewall (พอร์ต " + port + ")...", null, (_, _) => Firewall.Allow(null, port, "NgernKaoServer"));
        var auto = new ToolStripMenuItem("เปิดโปรแกรมเองเมื่อเข้า Windows") { Checked = Autostart.IsOn, CheckOnClick = true };
        auto.CheckedChanged += (_, _) => { try { Autostart.Set(auto.Checked); } catch (Exception e) { Ui.Message(e.Message); } };
        menu.Items.Add(auto);
        menu.Items.Add("เปิดโฟลเดอร์ข้อมูล", null, (_, _) => { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + Program.DataFolder + "\"")?.Dispose(); } catch { } });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("ออกจากโปรแกรม (เครื่องแคชเชียร์จะสร้าง QR ไม่ได้)", null, (_, _) =>
        {
            if (MessageBox.Show("ปิด NgernKaoServer?\nเครื่องแคชเชียร์ทุกเครื่องจะสร้าง QR ไม่ได้จนกว่าจะเปิดใหม่", AppInfo.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                ExitThread();
        });
        tray = new NotifyIcon { Icon = TrayKit.MakeIcon(Color.FromArgb(21, 94, 117)), Text = "เงินเข้า เครื่องเจ้าของ " + AppInfo.Version + " · พอร์ต " + port, ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => Program.OpenAdmin(port);

        try
        {
            web = ServerApp.Build(new ServerOptions { DataFolder = Program.DataFolder, Urls = "http://0.0.0.0:" + port, QrSvg = Ui.QrSvg, Version = AppInfo.Version });
            web.StartAsync().GetAwaiter().GetResult();
            Log.Write("server started " + AppInfo.Version + " on port " + port);
        }
        catch (Exception e)
        {
            Log.Write("server not started: " + e.Message);
            Ui.Message("เปิด NgernKaoServer ที่พอร์ต " + port + " ไม่ได้: " + e.Message + "\nอาจมีโปรแกรมอื่นใช้พอร์ตนี้อยู่");
            tray.Visible = false;
            Environment.Exit(1);
        }
        if (!Autostart.IsOn && noPin) { try { Autostart.Set(true); auto.Checked = true; } catch { } } // a new owner's PC: start with Windows
        if (noPin)
        {
            tray.ShowBalloonTip(10000, AppInfo.ThaiName, "เริ่มใช้งาน: เปิดหน้าผู้ดูแลเพื่อตั้ง PIN และเพิ่มบัญชีรับเงิน", ToolTipIcon.Info);
            Program.OpenAdmin(port);
        }
        else tray.ShowBalloonTip(3000, AppInfo.ThaiName, "ทำงานอยู่ที่พอร์ต " + port + " — ดับเบิลคลิกไอคอนเพื่อเปิดหน้าผู้ดูแล", ToolTipIcon.Info);
    }

    protected override void ExitThreadCore()
    {
        try { web?.StopAsync().Wait(3000); } catch { }
        tray.Visible = false;
        tray.Dispose();
        base.ExitThreadCore();
    }
}
