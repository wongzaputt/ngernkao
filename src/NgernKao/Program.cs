namespace NgernKao;

// NgernKao (เงินเข้า) for a shop with one PC: the hotkey reads the total of
// the Express cash-sale or billing-note screen, asks the cashier to confirm
// it and pick the account, then shows a PromptPay QR for that amount. Never
// automatic: one key press, one confirmation, and no QR when the amount read
// is not a valid amount. The accounts are locked with the owner's PIN (Vault).
static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        AppInfo.Init("NgernKao", "เงินเข้า");
        if (args.Length == 2 && args[0] == "--probe") { TrayKit.Probe(args[1], Config.Load().ExpressFolder); return; }
        if (args.Length >= 1 && args[0] == "--preview") { ApplicationConfiguration.Initialize(); TrayKit.Preview(args, Config.Load().ExpressFolder); return; }
        using var single = new Mutex(true, @"Local\NgernKao", out var first);
        if (!first) return; // already running in the tray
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
    Config cfg = Config.Load();
    bool busy;
    TabletServer? tablet;
    string tabletSetup = "";
    int screenSeq; // the latest screen sent to the tablets

    public TrayApp()
    {
        var menu = new ContextMenuStrip();
        qrItem = new ToolStripMenuItem("", null, async (_, _) => await MakeQr());
        menu.Items.Add(qrItem);
        menu.Items.Add("ตั้งค่า...", null, (_, _) => OpenSettings());
        menu.Items.Add("บันทึก QR (ใส่ PIN)...", null, (_, _) => OpenLog());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("ออกจากโปรแกรม", null, (_, _) => ExitThread());
        tray = new NotifyIcon { Icon = TrayKit.MakeIcon(Color.FromArgb(22, 163, 74)), ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => OpenSettings();
        hotkeys = new HotkeyWindow(async () => await MakeQr(), cfg.Hotkey);
        UpdateTip();

        if (!hotkeys.Registered)
            tray.ShowBalloonTip(8000, AppInfo.ThaiName, "ใช้ปุ่มลัด " + hotkeys.Combo + " ไม่ได้ (โปรแกรมอื่นใช้อยู่) — เปลี่ยนปุ่มลัดในตั้งค่า → ทั่วไป หรือคลิกขวาที่ไอคอนแล้วเลือกสร้าง QR", ToolTipIcon.Warning);
        else if (cfg.Accounts.Count > 0 && !Vault.IsLocked)
            tray.ShowBalloonTip(10000, AppInfo.ThaiName, "บัญชีรับเงินยังไม่ได้ล็อก — เปิดตั้งค่าแล้วตั้ง PIN 6 หลัก เพื่อไม่ให้ใครแก้บัญชีได้", ToolTipIcon.Warning);
        else
            tray.ShowBalloonTip(3000, AppInfo.ThaiName, "พร้อมใช้งาน — เปิดบิลใน Express (ไม่อยู่ระหว่างแก้ไข) แล้วกด " + hotkeys.Combo, ToolTipIcon.Info);
        updates = new UpdateNotifier(tray, () => cfg.CheckUpdates);
        Log.Write("started " + AppInfo.Version + " (" + Environment.ProcessPath + ")");
        StartTablet();
        if (!cfg.IsSet) OpenSettings();
    }

    // The tray tip shows the accounts' fingerprint, so the owner sees a change at a glance.
    void UpdateTip()
    {
        var v = Vault.Read(cfg);
        qrItem.Text = "สร้าง QR จากยอดใน Express (" + hotkeys.Combo + ")" + (hotkeys.Registered ? "" : " — ปุ่มลัดใช้ไม่ได้");
        var tip = AppInfo.ThaiName + " " + AppInfo.Version + " (" + hotkeys.Combo + ")" + (v.Fingerprint != "" ? " · รหัสชุดบัญชี " + v.Fingerprint : v.Locked ? "" : " · ยังไม่ล็อกบัญชี");
        tray.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    string Shop
    {
        get
        {
            var a = Vault.Read(cfg).Accounts;
            return a.Count > 0 ? a[Math.Clamp(cfg.DefaultAccount, 0, a.Count - 1)].Name : AppInfo.ThaiName;
        }
    }

    // Starts, restarts or stops the tablet server to match the settings.
    void StartTablet()
    {
        var want = cfg.Tablet && cfg.TabletKey != "" ? cfg.TabletPort + "/" + cfg.TabletKey : "";
        if (want == tabletSetup && (tablet != null || want == ""))
        {
            tablet?.Show(TabletScreen.Idle(Shop));
            return;
        }
        tablet?.Dispose();
        tablet = null;
        tabletSetup = want;
        if (want == "") return;
        try
        {
            tablet = new TabletServer(cfg.TabletPort, cfg.TabletKey, TabletScreen.Idle(Shop));
            Log.Write("tablet server on port " + tablet.Port);
        }
        catch (Exception e)
        {
            tabletSetup = "";
            Log.Write("tablet server not started: " + e.Message);
            tray.ShowBalloonTip(10000, AppInfo.ThaiName, "เปิดหน้าจอแท็บเล็ตที่พอร์ต " + cfg.TabletPort + " ไม่ได้ (" + e.Message + ") — เปลี่ยนพอร์ตในหน้าตั้งค่า", ToolTipIcon.Warning);
        }
    }

    void OpenSettings()
    {
        if (busy) return;
        busy = true;
        try
        {
            using var f = new SettingsForm(Config.Load());
            f.ShowDialog();
            cfg = Config.Load();
            if (cfg.Hotkey != hotkeys.Combo && !hotkeys.Set(cfg.Hotkey))
                tray.ShowBalloonTip(8000, AppInfo.ThaiName, "ใช้ปุ่มลัด " + cfg.Hotkey + " ไม่ได้ (โปรแกรมอื่นใช้อยู่) — เลือกปุ่มอื่นในตั้งค่า → ทั่วไป", ToolTipIcon.Warning);
            StartTablet();
            UpdateTip();
        }
        finally { busy = false; }
    }

    void OpenLog()
    {
        if (busy) return;
        if (!Vault.IsLocked) { Ui.Message("ยังไม่ได้ตั้ง PIN — บันทึก QR เริ่มเก็บหลังตั้ง PIN ในหน้าตั้งค่า", false); return; }
        busy = true;
        try
        {
            using var key = LogForm.AskPin();
            if (key == null) return;
            using var f = new LogForm(key);
            f.ShowDialog();
        }
        finally { busy = false; }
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
            cfg = Config.Load();
            var vault = Vault.Read(cfg);
            if (vault.Problem != "") { Log.Write("accounts refused: " + vault.Problem); Ui.Message(vault.Problem); return; }
            if (vault.Accounts.Count == 0)
            {
                Ui.Message("ยังไม่ได้ตั้งบัญชีรับเงิน");
                busy = false;
                OpenSettings();
                return;
            }
            var read = ExpressReader.Read();
            // Every window of this QR opens on Express's screen, never on the customer's.
            var customer = CustomerScreen.Find(cfg, read.Window);
            Ui.Aim(read.Window, customer);
            if (cfg.CustomerScreen) Log.Write(customer != null ? "customer screen " + CustomerScreen.Describe(customer) : "customer screen: Windows sees " + Screen.AllScreens.Length + " screen(s)");
            Log.Write("read Express " + T() + ": " + (read.Ok ? read.Kind + " " + read.DocNo + " " + Money.Baht(read.Amount) : "not read: " + read.Message + (read.Detail != "" ? " [" + read.Detail + "]" : "")));
            if (!read.Ok) { Ui.Message(read.Message); return; }
            if (read.Amount > PromptPay.MaxAmount) { Ui.Message("ยอด " + Money.Baht(read.Amount) + " บาท เกินกว่าที่ QR รองรับ — ไม่สร้าง QR"); return; }
            // The items for the customer screens and the slip are read meanwhile.
            var tab = tablet;
            bool showItems = cfg.ShowItems && (customer != null || tab != null);
            var items = read.Kind == "sale" && cfg.ExpressFolder != "" && (showItems || cfg.PrinterName != "")
                ? Task.Run(() => ExpressData.Read(cfg.ExpressFolder, read.DocNo, read.Amount))
                : null;

            Account acc;
            var warning = vault.Locked ? "" : "บัญชีรับเงินยังไม่ได้ล็อก — ให้เจ้าของตั้ง PIN ในหน้าตั้งค่า";
            var repeats = RepeatIndex.Load(Vault.RepeatFile);
            var seen = repeats.Of(read.DocNo);
            if (seen.Count > 0) Log.Write("bill " + read.DocNo + " had " + seen.Count + " QR before");
            using (var confirm = new ConfirmForm(read, vault.Accounts, cfg.DefaultAccount, warning, vault.Fingerprint, RepeatIndex.Warning(read.DocNo, seen)))
            {
                confirm.Shown += (_, _) => Log.Write("confirm window shown " + T() + (Native.GetForegroundWindow() == confirm.Handle ? "" : " but NOT in front (in front: " + Log.Foreground() + ")"));
                var answer = confirm.ShowDialog();
                Log.Write("confirm " + (answer == DialogResult.OK ? "OK" : "cancelled") + " " + T());
                if (answer != DialogResult.OK) return;
                acc = confirm.Selected;
            }

            // The bill must still show the same total, and the accounts must not have changed.
            var again = ExpressReader.Read();
            if (!again.Ok || again.Amount != read.Amount || again.DocNo != read.DocNo)
            {
                Ui.Message("ยอดใน Express เปลี่ยนไประหว่างยืนยัน (" + (again.Ok ? Money.Baht(again.Amount) : again.Message) + ") — ยังไม่สร้าง QR กดใหม่อีกครั้ง");
                return;
            }
            var now = Vault.Read(cfg);
            if (now.Problem != "" || now.Fingerprint != vault.Fingerprint) { Ui.Message(now.Problem != "" ? now.Problem : "บัญชีรับเงินเปลี่ยนไประหว่างยืนยัน — กดใหม่อีกครั้ง"); return; }
            var payload = Payee.Payload(acc.PromptPayId, read.Amount);
            int repeat = 0;
            try
            {
                repeats = RepeatIndex.Load(Vault.RepeatFile); // another Windows user may have added one meanwhile
                repeat = repeats.Add(read.DocNo, DateTime.Now, read.Amount, Environment.UserName);
                repeats.Save(Vault.RepeatFile);
            }
            catch (Exception e) { Log.Write("repeat list not written: " + e.Message); }
            try { Vault.Append(new { type = "qr", doc = read.DocNo, kind = read.Kind, amount = read.Amount, account = acc.Name, mask = acc.Masked, repeat }); }
            catch (Exception e) { Log.Write("qr log not written: " + e.Message); }

            var (bill, itemsWhy) = await TrayKit.Items(items, read);
            var printBill = bill;
            var printWhy = itemsWhy != "" ? itemsWhy : read.Kind != "sale" ? "ไม่ใช่บิลขาย" : cfg.ExpressFolder == "" ? "ยังไม่ได้ตั้งโฟลเดอร์ข้อมูล Express" : "";
            if (!showItems) (bill, itemsWhy) = (null, "");

            string tabletLine = "";
            int seq = ++screenSeq;
            if (tab != null)
            {
                tab.Show(TabletScreen.Qr(acc.Name, acc.Detail, read.Amount, read.Note, Ui.QrSvg(payload), bill));
                int n = tab.Clients;
                tabletLine = n > 0 ? "QR แสดงบนแท็บเล็ตแล้ว" + (n > 1 ? " " + n + " เครื่อง" : "") : "แท็บเล็ตจอลูกค้ายังไม่ได้เชื่อมต่อ";
            }
            using var show = new QrForm(payload, acc, read.Amount, read.Note, customer, bill, itemsWhy, cfg: cfg, printBill: printBill, printWhy: printWhy, tablet: tabletLine, fingerprint: vault.Fingerprint);
            show.Shown += (_, _) => Log.Write("QR window shown " + T() + (Native.GetForegroundWindow() == show.Handle ? "" : " but NOT in front (in front: " + Log.Foreground() + ")"));
            try { show.ShowDialog(); }
            finally
            {
                Log.Write("QR window closed " + T());
                if (tab != null)
                {
                    // Thank you, then the welcome screen, unless another QR came first.
                    tab.Show(TabletScreen.Thanks(Shop));
                    var shop = Shop;
                    _ = Task.Delay(3000).ContinueWith(_ => { if (seq == screenSeq) tab.Show(TabletScreen.Idle(shop)); });
                }
            }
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
        tablet?.Dispose();
        updates.Dispose();
        hotkeys.Dispose();
        tray.Visible = false;
        tray.Dispose();
        base.ExitThreadCore();
    }
}
