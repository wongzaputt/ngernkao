using static NgernKao.Ui;

namespace NgernKao.Client;

// NgernKaoClient: the hotkey (Ctrl+Alt+Q) reads the total of the Express screen, asks the
// cashier to confirm it and pick an account the owner allows this PC, then
// asks NgernKaoServer (on the owner's PC) for the QR. This PC never holds a
// PromptPay ID, and cannot make a QR when the owner's PC does not answer.
static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        AppInfo.Init("NgernKaoClient", "เงินเข้า (เครื่องแคชเชียร์)");
        if (args.Length == 2 && args[0] == "--probe") { TrayKit.Probe(args[1], ClientConfig.Load().ExpressFolder); return; }
        if (args.Length >= 1 && args[0] == "--preview") { ApplicationConfiguration.Initialize(); TrayKit.Preview(args, ClientConfig.Load().ExpressFolder); return; }
        using var single = new Mutex(true, @"Local\NgernKaoClient", out var first);
        if (!first) return;
        Autostart.RemoveOldUserEntry(); // before 0.4: a per-user entry for an exe put anywhere
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}

sealed class TrayApp : ApplicationContext
{
    readonly NotifyIcon tray;
    readonly HotkeyWindow hotkeys;
    readonly ToolStripMenuItem qrItem;
    readonly UpdateNotifier updates;
    ClientConfig cfg = ClientConfig.Load();
    bool busy;

    public TrayApp()
    {
        var menu = new ContextMenuStrip();
        qrItem = new ToolStripMenuItem("", null, async (_, _) => await MakeQr());
        menu.Items.Add(qrItem);
        menu.Items.Add("ตั้งค่า...", null, (_, _) => OpenSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("ออกจากโปรแกรม", null, (_, _) => ExitThread());
        tray = new NotifyIcon { Icon = TrayKit.MakeIcon(Color.FromArgb(37, 99, 235)), ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => OpenSettings();
        hotkeys = new HotkeyWindow(async () => await MakeQr(), cfg.Hotkey);
        ShowHotkey();
        if (!hotkeys.Registered)
            tray.ShowBalloonTip(8000, AppInfo.ThaiName, "ใช้ปุ่มลัด " + hotkeys.Combo + " ไม่ได้ (โปรแกรมอื่นใช้อยู่) — เปลี่ยนปุ่มลัดในตั้งค่า → ทั่วไป หรือคลิกขวาที่ไอคอนแล้วเลือกสร้าง QR", ToolTipIcon.Warning);
        else if (cfg.IsSet)
            tray.ShowBalloonTip(3000, AppInfo.ThaiName, "พร้อมใช้งาน — เปิดบิลใน Express (ไม่อยู่ระหว่างแก้ไข) แล้วกด " + hotkeys.Combo, ToolTipIcon.Info);
        updates = new UpdateNotifier(tray, () => cfg.CheckUpdates);
        Log.Write("started " + AppInfo.Version + " (" + Environment.ProcessPath + ")");
        if (!cfg.IsSet) OpenSettings();
    }

    void OpenSettings()
    {
        if (busy) return;
        busy = true;
        try
        {
            using var f = new SettingsForm(ClientConfig.Load());
            f.ShowDialog();
            cfg = ClientConfig.Load();
            if (cfg.Hotkey != hotkeys.Combo && !hotkeys.Set(cfg.Hotkey))
                tray.ShowBalloonTip(8000, AppInfo.ThaiName, "ใช้ปุ่มลัด " + cfg.Hotkey + " ไม่ได้ (โปรแกรมอื่นใช้อยู่) — เลือกปุ่มอื่นในตั้งค่า → ทั่วไป", ToolTipIcon.Warning);
            ShowHotkey();
        }
        finally { busy = false; }
    }

    void ShowHotkey()
    {
        qrItem.Text = "สร้าง QR จากยอดใน Express (" + hotkeys.Combo + ")" + (hotkeys.Registered ? "" : " — ปุ่มลัดใช้ไม่ได้");
        var tip = "เงินเข้า เครื่องแคชเชียร์ " + AppInfo.Version + " (" + hotkeys.Combo + ")";
        tray.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    async Task MakeQr()
    {
        if (busy) { Log.Write("hotkey ignored: a window of this program is still open"); return; }
        busy = true;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string T() => clock.ElapsedMilliseconds + " ms";
        Log.Write(hotkeys.Combo + " · v" + AppInfo.Version + " · in front: " + Log.Foreground());
        try
        {
            cfg = ClientConfig.Load();
            var key = cfg.Key;
            if (!cfg.IsSet || key == "")
            {
                Ui.Message("เครื่องนี้ยังไม่ได้จับคู่กับเครื่องเจ้าของ");
                busy = false;
                OpenSettings();
                return;
            }
            var read = ExpressReader.Read();
            var customer = CustomerScreen.Find(cfg, read.Window);
            Ui.Aim(read.Window, customer);
            if (cfg.CustomerScreen) Log.Write(customer != null ? "customer screen " + CustomerScreen.Describe(customer) : "customer screen: Windows sees " + Screen.AllScreens.Length + " screen(s)");
            Log.Write("read Express " + T() + ": " + (read.Ok ? read.Kind + " " + read.DocNo + " " + Money.Baht(read.Amount) : "not read: " + read.Message + (read.Detail != "" ? " [" + read.Detail + "]" : "")));
            if (!read.Ok) { Ui.Message(read.Message); return; }

            var server = new ServerClient(cfg.ServerUrl, key);
            var info = await server.Info(read.DocNo);
            Log.Write("server answered " + T() + ": " + info.Accounts.Count + " accounts, " + info.Tablets + " tablets" + (info.TabletOnly ? ", tablet only" : ""));
            if (info.Accounts.Count == 0) { Ui.Message("เจ้าของยังไม่ได้ให้เครื่องนี้ใช้บัญชีรับเงินใด — ตั้งที่เครื่องเจ้าของ"); return; }
            if (read.Amount > info.MaxAmount) { Ui.Message("ยอด " + Money.Baht(read.Amount) + " บาท เกินเพดานที่เจ้าของตั้งไว้ (" + Money.Baht(info.MaxAmount) + " บาท) — ไม่สร้าง QR"); return; }

            // The Express folder and "show the items" come from the owner's PC.
            // Until the owner sets one, a folder set here by an earlier version is still used.
            var folder = info.ExpressFolder is { Length: > 0 } owners ? owners : cfg.ExpressFolder;
            bool itemsOn = info.ShowItems ?? cfg.ShowItems;
            if (info.ExpressFolder is { Length: > 0 } && cfg.ExpressFolder != "")
            {
                cfg.ExpressFolder = ""; // set on the owner's PC now: not kept here
                try { cfg.Save(); } catch { }
            }
            // The items go to the server for the tablets, and stay here for the extra screen and the slip.
            bool printing = cfg.PrinterName != "" && !info.TabletOnly;
            bool showItems = itemsOn && ((customer != null && !info.TabletOnly) || info.Tablets > 0 || info.TabletOnly);
            var items = read.Kind == "sale" && folder != "" && (showItems || printing)
                ? Task.Run(() => ExpressData.Read(folder, read.DocNo, read.Amount))
                : null;

            var accounts = info.Accounts.Select(a => new Account { Id = a.Id, Name = a.Name, Detail = a.Detail, Mask = a.Mask }).ToList();
            int def = Math.Max(0, accounts.FindIndex(a => a.Id == info.DefaultAccountId));
            Account acc;
            var seen = (info.Seen ?? []).Select(h => new RepeatIndex.Hit(h.At, h.Amount, h.Where)).ToList();
            if (seen.Count > 0) Log.Write("bill " + read.DocNo + " had " + seen.Count + " QR before");
            using (var confirm = new ConfirmForm(read, accounts, def, info.TabletOnly ? "เครื่องนี้ให้ลูกค้าสแกน QR ที่แท็บเล็ตเท่านั้น" : "", repeat: RepeatIndex.Warning(read.DocNo, seen)))
            {
                var answer = confirm.ShowDialog();
                Log.Write("confirm " + (answer == DialogResult.OK ? "OK" : "cancelled") + " " + T());
                if (answer != DialogResult.OK) return;
                acc = confirm.Selected;
            }
            var again = ExpressReader.Read();
            if (!again.Ok || again.Amount != read.Amount || again.DocNo != read.DocNo)
            {
                Ui.Message("ยอดใน Express เปลี่ยนไประหว่างยืนยัน (" + (again.Ok ? Money.Baht(again.Amount) : again.Message) + ") — ยังไม่สร้าง QR กดใหม่อีกครั้ง");
                return;
            }

            var (bill, itemsWhy) = await TrayKit.Items(items, read);
            if (folder != "") itemsWhy = itemsWhy.Replace(folder, "โฟลเดอร์ที่ตั้งไว้ที่เครื่องเจ้าของ", StringComparison.OrdinalIgnoreCase); // not shown at the cash desk
            var qr = await server.Qr(new Api.QrRequest(acc.Id, read.Amount, read.DocNo, read.Note, Environment.UserName, Environment.MachineName, AppInfo.Version,
                bill != null && showItems ? Api.ToDto(bill) : null));
            Log.Write("QR " + qr.QrId + " made " + T());
            if (qr.Amount != read.Amount || (qr.Payload != null && !qr.Payload.Contains(read.Amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))))
            {
                Ui.Message("เครื่องเจ้าของสร้าง QR ยอด " + Money.Baht(qr.Amount) + " ไม่ตรงกับ " + Money.Baht(read.Amount) + " — อย่าใช้ QR นี้");
                return;
            }
            var printBill = bill;
            var printWhy = itemsWhy != "" ? itemsWhy : read.Kind != "sale" ? "ไม่ใช่บิลขาย" : folder == "" ? "เครื่องเจ้าของยังไม่ได้ตั้งโฟลเดอร์ข้อมูล Express" : "";
            var screenBill = itemsOn && customer != null ? bill : null;
            var tabletLine = qr.Tablets > 0 ? "QR แสดงบนแท็บเล็ตแล้ว" + (qr.Tablets > 1 ? " " + qr.Tablets + " เครื่อง" : "")
                           : info.TabletOnly ? "⚠ แท็บเล็ตของเครื่องนี้ยังไม่ได้เชื่อมต่อ — ลูกค้าสแกนไม่ได้" : "";
            var shown = new Account { Id = acc.Id, Name = qr.Title, Detail = qr.Detail, Mask = acc.Mask };
            using var show = new QrForm(qr.Payload, shown, qr.Amount, read.Note, customer, screenBill, itemsOn && customer != null ? itemsWhy : "",
                cfg: cfg, printBill: printBill, printWhy: printWhy, tablet: tabletLine);
            try { show.ShowDialog(); }
            finally
            {
                Log.Write("QR window closed " + T());
                _ = server.Close(qr.QrId);
            }
        }
        catch (ServerException e)
        {
            Log.Write("server " + T() + ": " + e.Message);
            Ui.Message(e.Message);
        }
        catch (Exception e)
        {
            Log.Write("error " + T() + ": " + e.GetType().Name + " " + e.Message);
            Ui.Message("เกิดข้อผิดพลาด: " + e.Message);
        }
        finally
        {
            busy = false;
            Ui.Work = null;
        }
    }

    protected override void ExitThreadCore()
    {
        updates.Dispose();
        hotkeys.Dispose();
        tray.Visible = false;
        tray.Dispose();
        base.ExitThreadCore();
    }
}

// The owner's PC (address, pairing), then the shared tabs.
sealed class SettingsForm : Form
{
    public SettingsForm(ClientConfig cfg)
    {
        Text = AppInfo.Title + " — ตั้งค่า";
        Place(this);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        TopMost = true;
        Font = F(11);
        ClientSize = new Size(S(680), S(580));
        int L = S(16), W = S(620);
        var tabs = new TabControl { Bounds = new Rectangle(S(10), S(10), S(660), S(496)) };
        var p = new TabPage("เครื่องเจ้าของ") { BackColor = Color.White, UseVisualStyleBackColor = true };
        tabs.TabPages.Add(p);
        Label Hint(string text, int y, int h) => new() { Text = text, ForeColor = Color.DimGray, Font = F(9), Bounds = new Rectangle(L, y, W, h) };

        var url = new TextBox { Text = cfg.ServerUrl, PlaceholderText = "เช่น http://192.168.1.10:8766", Bounds = new Rectangle(S(170), S(16), S(466), S(28)) };
        var name = new TextBox { Text = cfg.DeviceName != "" ? cfg.DeviceName : Environment.MachineName, MaxLength = 60, Bounds = new Rectangle(S(170), S(54), S(466), S(28)) };
        var code = new TextBox { PlaceholderText = "รหัส 6 หลัก", MaxLength = 6, Font = F(16), TextAlign = HorizontalAlignment.Center, Bounds = new Rectangle(S(170), S(92), S(180), S(36)) };
        var pair = new Button { Text = "จับคู่", Bounds = new Rectangle(S(360), S(92), S(130), S(36)) };
        var test = new Button { Text = "ทดสอบการเชื่อมต่อ", Bounds = new Rectangle(L, S(140), S(220), S(36)) };
        var state = new Label { Bounds = new Rectangle(L, S(184), W, S(120)) };
        p.Controls.AddRange([
            new Label { Text = "ที่อยู่เครื่องเจ้าของ", Bounds = new Rectangle(L, S(16), S(150), S(28)), TextAlign = ContentAlignment.MiddleLeft }, url,
            new Label { Text = "ชื่อเครื่องนี้", Bounds = new Rectangle(L, S(54), S(150), S(28)), TextAlign = ContentAlignment.MiddleLeft }, name,
            new Label { Text = "รหัสจับคู่", Bounds = new Rectangle(L, S(92), S(150), S(36)), TextAlign = ContentAlignment.MiddleLeft }, code, pair, test, state,
            Hint("ที่เครื่องเจ้าของ เปิดหน้าผู้ดูแลของ NgernKaoServer → เครื่องแคชเชียร์ → สร้างรหัสจับคู่ แล้วใส่รหัสที่นี่ (ใช้ได้ครั้งเดียว ภายใน 10 นาที)\n" +
                 "เครื่องนี้ไม่เก็บเลขพร้อมเพย์ เครื่องเจ้าของเป็นผู้สร้าง QR ทุกใบ บัญชีที่เลือกได้และโหมดสแกนจากแท็บเล็ตตั้งที่เครื่องเจ้าของ\n" +
                 "ถ้าติดต่อเครื่องเจ้าของไม่ได้ จะสร้าง QR ไม่ได้", S(310), S(90))]);

        void ShowState(string text, bool ok) { state.ForeColor = ok ? Green : Red; state.Text = text; }
        if (cfg.IsSet) ShowState("จับคู่แล้ว — กดทดสอบการเชื่อมต่อเพื่อดูบัญชีที่เครื่องนี้ใช้ได้", true);
        else ShowState("ยังไม่ได้จับคู่", false);

        string pendingKey = "", pendingUrl = "";
        pair.Click += async (_, _) =>
        {
            var u = ServerClient.Normalize(url.Text);
            if (u == "") { ShowState("ใส่ที่อยู่เครื่องเจ้าของ", false); return; }
            pair.Enabled = false;
            ShowState("กำลังจับคู่... (รอเครื่องเจ้าของได้ถึง " + ServerClient.PairSeconds + " วินาที)", true);
            try
            {
                var r = await new ServerClient(u, "", ServerClient.PairSeconds).Pair(code.Text, name.Text);
                pendingKey = r.Key;
                pendingUrl = u;
                url.Text = u;
                code.Text = "";
                ShowState("✓ จับคู่แล้วเป็นเครื่อง \"" + r.DeviceName + "\" — กดบันทึก", true);
            }
            catch (ServerException ex) { ShowState("✗ " + ex.Message, false); }
            pair.Enabled = true;
        };
        test.Click += async (_, _) =>
        {
            var k = pendingKey != "" ? pendingKey : cfg.Key;
            var u = pendingUrl != "" ? pendingUrl : ServerClient.Normalize(url.Text);
            if (k == "") { ShowState("ยังไม่ได้จับคู่", false); return; }
            test.Enabled = false;
            ShowState("กำลังทดสอบ... (รอเครื่องเจ้าของได้ถึง " + ServerClient.PairSeconds + " วินาที)", true);
            try
            {
                var i = await new ServerClient(u, k, ServerClient.PairSeconds).Info();
                ShowState("✓ เชื่อมต่อได้ — เครื่อง \"" + i.Device + "\"" + (i.TabletOnly ? " · สแกนจากแท็บเล็ตเท่านั้น" : "") + " · แท็บเล็ตต่ออยู่ " + i.Tablets + " เครื่อง\nบัญชีที่ใช้ได้: " +
                          (i.Accounts.Count == 0 ? "(ยังไม่มี)" : string.Join(", ", i.Accounts.Select(a => a.Name + " " + a.Mask))), true);
            }
            catch (ServerException ex) { ShowState("✗ " + ex.Message, false); }
            test.Enabled = true;
        };

        var common = new CommonTabs(tabs, cfg, !cfg.IsSet, "เครื่องแคชเชียร์ของร้านที่ใช้ NgernKaoServer · โฟลเดอร์ข้อมูล Express ตั้งที่เครื่องเจ้าของ", dataTab: false);
        var result = new Label { Bounds = new Rectangle(S(12), S(512), S(360), S(56)), ForeColor = Red };
        var save = new Button { Text = "บันทึก", Bounds = new Rectangle(S(380), S(518), S(140), S(44)), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "ยกเลิก", Bounds = new Rectangle(S(530), S(518), S(140), S(44)), DialogResult = DialogResult.Cancel };
        Controls.AddRange([tabs, result, save, cancel]);
        AcceptButton = save;
        CancelButton = cancel;

        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK) return;
            if (!common.Confirm(this, tabs)) { e.Cancel = true; return; }
            var u = ServerClient.Normalize(url.Text);
            if (pendingKey != "") { cfg.Key = pendingKey; cfg.ServerUrl = pendingUrl; }
            else if (u != cfg.ServerUrl && cfg.IsSet) cfg.ServerUrl = u; // the owner's PC got a new address
            cfg.DeviceName = name.Text.Trim();
            common.ApplyTo(cfg);
            try { cfg.Save(); }
            catch (Exception ex) { result.Text = "✗ บันทึกไม่ได้: " + ex.Message; e.Cancel = true; return; }
        };
    }
}
