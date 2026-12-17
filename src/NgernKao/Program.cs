using System.Drawing.Drawing2D;

namespace NgernKao;

// NgernKao (เงินเข้า): on the cashier PC, Ctrl+Alt+Q reads the total of the
// Express cash-sale or billing-note screen, asks the cashier to confirm it and
// pick the account, then shows a PromptPay QR for that amount. Never
// automatic: one key press, one confirmation, and no QR when the amount read
// is not a valid amount.
static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // --probe <file>: what would be read from Express, for finding problems.
        if (args.Length == 2 && args[0] == "--probe")
        {
            var r = ExpressReader.Read();
            var text = $"{AppInfo.Title}\nok={r.Ok}\ndetail={r.Detail}\nkind={r.Kind}\nscreen={r.Screen}\namount={r.Amount}\nraw={r.Raw}\ndoc={r.DocNo}\ncustomer={r.Customer}\nmessage={r.Message}\n";
            if (r.Ok && r.Kind == "sale")
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var (bill, why) = ExpressData.Read(Config.Load().ExpressFolder, r.DocNo, r.Amount);
                text += $"items_ms={sw.ElapsedMilliseconds}\nitems_why={why}\n";
                if (bill != null)
                {
                    text += $"items_folder={bill.Folder}\nitems_amount={bill.Amount}\nitems_discount={bill.Discount}\nitems_vat={bill.Vat}\nitems_net={bill.Net}\n";
                    foreach (var l in bill.Lines) text += $"item={l.Name} | {l.Qty} {l.Unit} | {l.Price} | {l.Disc} | {l.Amount}\n";
                }
            }
            text += "\n---- windows ----\n" + ExpressReader.Diagnose();
            File.WriteAllText(args[1], text);
            return;
        }
        // --preview [bill no.]: a sample of the customer screen (not a payment
        // QR) for a few seconds on the customer screen, or on the main screen
        // when there is none. With a bill number: that bill's items.
        if (args.Length >= 1 && args[0] == "--preview")
        {
            ApplicationConfiguration.Initialize();
            var sc = CustomerScreen.Find(new Config { CustomerScreen = true }) ?? Screen.PrimaryScreen!;
            var bill = ExpressData.Sample();
            if (args.Length == 2)
            {
                var (b, why) = ExpressData.Read(Config.Load().ExpressFolder, args[1].Trim().ToUpperInvariant(), null);
                if (b == null) { Ui.Message(why); return; }
                bill = b;
            }
            var v = CustomerView.Sample(sc, bill);
            var t = new System.Windows.Forms.Timer { Interval = args.Length == 2 ? 60000 : 8000 }; // a real bill: time to watch it scroll
            t.Tick += (_, _) => v.Close();
            t.Start();
            v.Click += (_, _) => v.Close();
            Application.Run(v);
            return;
        }
        using var single = new Mutex(true, @"Local\NgernKao", out var first);
        if (!first) return; // already running in the tray
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}

sealed class TrayApp : ApplicationContext
{
    const int HotkeyId = 1;
    const uint ModAlt = 0x1, ModControl = 0x2, ModNoRepeat = 0x4000;
    readonly NotifyIcon tray;
    readonly HotkeyWindow hotkeys;
    Config cfg = Config.Load();
    bool busy;
    TabletServer? tablet;
    string tabletSetup = "";
    int screenSeq; // the latest screen sent to the tablets

    public TrayApp()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("สร้าง QR จากยอดใน Express (Ctrl+Alt+Q)", null, async (_, _) => await MakeQr());
        menu.Items.Add("ตั้งค่า...", null, (_, _) => OpenSettings());
        menu.Items.Add("เปิดโฟลเดอร์ log", null, (_, _) => OpenLogFolder());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("ออกจากโปรแกรม", null, (_, _) => ExitThread());
        tray = new NotifyIcon { Icon = MakeIcon(), Text = AppInfo.ThaiName + " " + AppInfo.Version + " (Ctrl+Alt+Q)", ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => OpenSettings();

        hotkeys = new HotkeyWindow(async () => await MakeQr());
        if (!Native.RegisterHotKey(hotkeys.Handle, HotkeyId, ModControl | ModAlt | ModNoRepeat, (uint)Keys.Q))
            tray.ShowBalloonTip(8000, AppInfo.ThaiName, "ใช้ปุ่มลัด Ctrl+Alt+Q ไม่ได้ (โปรแกรมอื่นใช้อยู่) — คลิกขวาที่ไอคอนแล้วเลือกสร้าง QR แทน", ToolTipIcon.Warning);
        else
            tray.ShowBalloonTip(3000, AppInfo.ThaiName, "พร้อมใช้งาน — เปิดบิลใน Express (ไม่อยู่ระหว่างแก้ไข) แล้วกด Ctrl+Alt+Q", ToolTipIcon.Info);
        Log.Write("started " + AppInfo.Version + " (" + Environment.ProcessPath + ")");
        StartTablet();
        if (!cfg.IsSet) OpenSettings();
    }

    // The shop's name on the tablet's welcome screen: the default account's.
    string Shop => cfg.Accounts.Count > 0 ? cfg.Accounts[Math.Clamp(cfg.DefaultAccount, 0, cfg.Accounts.Count - 1)].Name : AppInfo.ThaiName;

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
            StartTablet();
        }
        finally { busy = false; }
    }

    static void OpenLogFolder()
    {
        try
        {
            var dir = Path.GetDirectoryName(Log.FilePath)!;
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\"")?.Dispose();
        }
        catch (Exception e) { Ui.Message(e.Message); }
    }

    async Task MakeQr()
    {
        if (busy) { Log.Write("Ctrl+Alt+Q ignored: a window of this program is still open"); return; }
        busy = true;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        string T() => clock.ElapsedMilliseconds + " ms";
        Log.Write("Ctrl+Alt+Q · v" + AppInfo.Version + " · in front: " + Log.Foreground());
        try
        {
            cfg = Config.Load();
            if (!cfg.IsSet)
            {
                Ui.Message("ยังไม่ได้ตั้งบัญชีรับเงิน");
                busy = false;
                OpenSettings();
                return;
            }
            var read = ExpressReader.Read();
            // Every window of this QR opens on Express's screen, never on the customer's.
            var customer = CustomerScreen.Find(cfg);
            Ui.Aim(read.Window, customer);
            Log.Write("read Express " + T() + ": " + (read.Ok ? read.Kind + " " + read.DocNo + " " + Money.Baht(read.Amount) : "not read: " + read.Message + (read.Detail != "" ? " [" + read.Detail + "]" : "")));
            if (!read.Ok)
            {
                Ui.Message(read.Message);
                return;
            }
            if (read.Amount > PromptPay.MaxAmount)
            {
                Ui.Message("ยอด " + Money.Baht(read.Amount) + " บาท เกินกว่าที่ QR รองรับ — ไม่สร้าง QR");
                return;
            }
            // The items for the customer screens and the printed slip are read
            // meanwhile; the QR never waits long for them.
            var tab = tablet;
            bool showItems = cfg.ShowItems && (customer != null || tab != null);
            var items = read.Kind == "sale" && cfg.ExpressFolder != "" && (showItems || cfg.PrinterName != "")
                ? Task.Run(() => ExpressData.Read(cfg.ExpressFolder, read.DocNo, read.Amount))
                : null;

            Account acc;
            using (var confirm = new ConfirmForm(read, cfg.Accounts, cfg.DefaultAccount))
            {
                confirm.Shown += (_, _) => Log.Write("confirm window shown " + T() + (Native.GetForegroundWindow() == confirm.Handle ? "" : " but NOT in front (in front: " + Log.Foreground() + ")"));
                var answer = confirm.ShowDialog();
                Log.Write("confirm " + (answer == DialogResult.OK ? "OK" : "cancelled") + " " + T());
                if (answer != DialogResult.OK) return;
                acc = confirm.Selected;
            }

            // The bill must still show the same total after the confirmation.
            var again = ExpressReader.Read();
            if (!again.Ok || again.Amount != read.Amount || again.DocNo != read.DocNo)
            {
                Ui.Message("ยอดใน Express เปลี่ยนไประหว่างยืนยัน (" + (again.Ok ? Money.Baht(again.Amount) : again.Message) + ") — ยังไม่สร้าง QR กดใหม่อีกครั้ง");
                return;
            }
            var payload = PromptPay.Payload(acc.PromptPayId, read.Amount);

            ExpressData.Bill? bill = null;
            string itemsWhy = "";
            if (items != null)
            {
                if (await Task.WhenAny(items, Task.Delay(3000)) == items) (bill, itemsWhy) = items.Result;
                else itemsWhy = "อ่านข้อมูล Express นานเกินไป";
                if (bill != null && (bill.DocNo != read.DocNo || bill.Net != read.Amount)) (bill, itemsWhy) = (null, "รายการไม่ตรงกับบิลบนจอ");
            }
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
            using var show = new QrForm(payload, acc, read.Amount, read.Note, customer, bill, itemsWhy, cfg: cfg, printBill: printBill, printWhy: printWhy, tablet: tabletLine);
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
        Native.UnregisterHotKey(hotkeys.Handle, HotkeyId);
        hotkeys.DestroyHandle();
        tray.Visible = false;
        tray.Dispose();
        base.ExitThreadCore();
    }

    // A small "฿" tray icon, drawn so no image file is needed.
    static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bg = new SolidBrush(Color.FromArgb(22, 163, 74));
            g.FillEllipse(bg, 0, 0, 31, 31);
            using var f = new Font("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel);
            TextRenderer.DrawText(g, "฿", f, new Rectangle(0, 0, 32, 32), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    sealed class HotkeyWindow : NativeWindow
    {
        const int WM_HOTKEY = 0x0312;
        readonly Action onHotkey;

        public HotkeyWindow(Action onHotkey)
        {
            this.onHotkey = onHotkey;
            CreateHandle(new CreateParams());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY) onHotkey();
            base.WndProc(ref m);
        }
    }
}
