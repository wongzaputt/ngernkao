using static NgernKao.Ui;

namespace NgernKao;

// The settings window, one tab per subject: the accounts that receive money,
// the Express data folder (optional, for the items), the extra screen, the
// tablet, the slip printer, and start with Windows.
sealed class SettingsForm : Form
{
    readonly List<Account> accounts;
    int def;
    readonly ListBox list;

    public SettingsForm(Config cfg)
    {
        accounts = cfg.Accounts.Select(a => new Account { Name = a.Name, Detail = a.Detail, PromptPayId = a.PromptPayId }).ToList();
        def = cfg.DefaultAccount;
        Text = AppInfo.Title + " — ตั้งค่า";
        Place(this);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        TopMost = true;
        Font = F(11);
        ClientSize = new Size(S(680), S(580));
        int L = S(16), W = S(620);

        var tabs = new TabControl { Bounds = new Rectangle(S(10), S(10), S(660), S(496)) };
        TabPage Page(string name) { var t = new TabPage(name) { BackColor = Color.White, UseVisualStyleBackColor = true }; tabs.TabPages.Add(t); return t; }
        Label Hint(string text, int y, int h = 40, int x = -1, int w = -1) =>
            new() { Text = text, ForeColor = Color.DimGray, Font = F(9), Bounds = new Rectangle(x < 0 ? L : x, y, w < 0 ? W : w, h) };

        // ---- 1. Accounts ----
        var pAcc = Page("บัญชีรับเงิน");
        var accLabel = new Label { Text = "บัญชีรับเงิน (★ = เลือกไว้ก่อนในหน้ายืนยันยอด)", Font = F(11, FontStyle.Bold), Bounds = new Rectangle(L, S(12), W, S(26)) };
        list = new ListBox { Bounds = new Rectangle(L, S(42), S(460), S(200)), IntegralHeight = false };
        var add = new Button { Text = "เพิ่ม...", Bounds = new Rectangle(S(490), S(42), S(146), S(34)) };
        var edit = new Button { Text = "แก้ไข...", Bounds = new Rectangle(S(490), S(80), S(146), S(34)) };
        var remove = new Button { Text = "ลบ", Bounds = new Rectangle(S(490), S(118), S(146), S(34)) };
        var star = new Button { Text = "★ ค่าเริ่มต้น", Bounds = new Rectangle(S(490), S(156), S(146), S(34)) };
        var testQr = new Button { Text = "ทดสอบสแกน QR 1 บาท", Bounds = new Rectangle(L, S(252), S(230), S(38)) };
        pAcc.Controls.AddRange([accLabel, list, add, edit, remove, star, testQr,
            Hint("สแกนด้วยแอปธนาคาร ตรวจชื่อบัญชีผู้รับ แล้วยกเลิก (ไม่ต้องโอนจริง)", S(252), S(38), S(256), S(380)),
            Hint("เงินเข้าบัญชีที่ผูกกับพร้อมเพย์นั้นที่ธนาคาร ตอนสร้าง QR เลือกบัญชีได้ด้วยการกดเลข 1–9\nQR พร้อมเพย์แบบนี้ส่งเลขที่บิลไปถึงธนาคารไม่ได้ ให้ตรวจว่าเงินเข้าจริงในแอปธนาคารของร้านทุกครั้ง", S(300), S(60))]);

        // ---- 2. Express data ----
        var pData = Page("ข้อมูล Express");
        var folder = new TextBox { Text = cfg.ExpressFolder, PlaceholderText = "ตัวอย่าง " + Config.ExampleExpressFolder, Bounds = new Rectangle(L, S(44), S(470), S(28)) };
        var browse = new Button { Text = "เลือก...", Bounds = new Rectangle(S(496), S(42), S(140), S(32)) };
        var folderState = new Label { Bounds = new Rectangle(L, S(78), W, S(26)) };
        var items = new CheckBox { Text = "แสดงรายการสินค้าข้าง QR บนจอลูกค้า (บิลขาย)", Checked = cfg.ShowItems, Bounds = new Rectangle(L, S(190), W, S(30)) };
        pData.Controls.AddRange([
            new Label { Text = "โฟลเดอร์ข้อมูลบริษัทใน Express (ไม่บังคับ)", Font = F(11, FontStyle.Bold), Bounds = new Rectangle(L, S(12), W, S(26)) },
            folder, browse, folderState,
            Hint("โฟลเดอร์ที่มีไฟล์ STCRD.DBF เช่น " + Config.ExampleExpressFolder + " หรือบน share เช่น \\\\SERVER\\EXPRESS\\DATA\\COMPANY69\n" +
                 "ใส่โฟลเดอร์ที่อยู่เหนือโฟลเดอร์บริษัทก็ได้ โปรแกรมหาเองว่าบิลอยู่ที่ไหน · เปิดอ่านอย่างเดียว ไม่แก้ข้อมูล Express\n" +
                 "ใช้แสดงรายการสินค้าบนจอลูกค้าและพิมพ์รายการ+QR เท่านั้น ยอดเงินใน QR อ่านจากหน้าจอ Express เสมอ", S(108), S(76)),
            items]);
        void CheckFolder()
        {
            var d = folder.Text.Trim().Trim('"');
            if (d == "") { folderState.ForeColor = Color.DimGray; folderState.Text = "ไม่ได้ตั้ง — จอลูกค้าแสดง QR อย่างเดียว"; }
            else if (ExpressData.LooksLikeData(d)) { folderState.ForeColor = Green; folderState.Text = "✓ พบไฟล์ข้อมูล Express"; }
            else { folderState.ForeColor = Red; folderState.Text = "✗ ไม่พบ STCRD.DBF ในโฟลเดอร์นี้หรือโฟลเดอร์ย่อย"; }
        }
        folder.Leave += (_, _) => CheckFolder();
        CheckFolder();

        // ---- 3. Extra screen ----
        var pScreen = Page("จอเสริม");
        var cust = new CheckBox { Text = "แสดง QR ให้ลูกค้าบนจอเสริม (ถ้ามี)", Checked = cfg.CustomerScreen, Bounds = new Rectangle(L, S(14), W, S(30)) };
        var screens = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(S(40), S(50), S(420), S(30)) };
        var identify = new Button { Text = "ทดสอบจอ", Bounds = new Rectangle(S(470), S(48), S(166), S(34)) };
        var screenHint = Hint("", S(88), S(44), S(40), S(596));
        var extra = CustomerScreen.Extra();
        screens.Items.Add("อัตโนมัติ (จอเสริมจอใดก็ได้)");
        foreach (var sc in extra) screens.Items.Add(CustomerScreen.Describe(sc));
        if (cfg.CustomerScreenId != "" && !extra.Exists(sc => sc.DeviceName == cfg.CustomerScreenId))
            screens.Items.Add(cfg.CustomerScreenId.Replace(@"\\.\", "") + " (ตอนนี้ไม่ได้เสียบ)");
        int chosen = extra.FindIndex(sc => sc.DeviceName == cfg.CustomerScreenId);
        screens.SelectedIndex = cfg.CustomerScreenId == "" ? 0 : chosen >= 0 ? chosen + 1 : screens.Items.Count - 1;
        screenHint.Text = extra.Count == 0
            ? "ตอนนี้ไม่พบจอเสริม — QR แสดงที่จอหลัก (เสียบจอแล้วตั้ง Windows เป็น Extend: กด Win+P → Extend)"
            : "พบจอเสริม " + extra.Count + " จอ · เมื่อไม่มีจอเสริม QR แสดงที่จอหลัก · เสียบ/ถอดจอระหว่างวันได้";
        pScreen.Controls.AddRange([cust, screens, identify, screenHint,
            Hint("จอเสริมแสดง QR เต็มจอ (และรายการสินค้าเมื่อตั้งโฟลเดอร์ข้อมูล Express) ไม่มีปุ่ม ไม่แย่งคีย์บอร์ดจากแคชเชียร์", S(140), S(44))]);

        // ---- 4. Tablet ----
        var pTab = Page("แท็บเล็ต");
        var key = cfg.TabletKey != "" ? cfg.TabletKey : TabletServer.NewKey();
        var tablet = new CheckBox { Text = "ใช้แท็บเล็ต (iPad / Android) เป็นจอลูกค้า ผ่าน Wi-Fi ของร้าน", Checked = cfg.Tablet, Bounds = new Rectangle(L, S(12), W, S(30)) };
        var portLabel = new Label { Text = "พอร์ต", Bounds = new Rectangle(S(40), S(50), S(60), S(28)), TextAlign = ContentAlignment.MiddleLeft };
        var port = new NumericUpDown { Minimum = 1024, Maximum = 65535, Value = cfg.TabletPort, Bounds = new Rectangle(S(100), S(50), S(100), S(28)) };
        var links = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Bounds = new Rectangle(S(40), S(86), S(400), S(70)), Font = F(10) };
        var linkQr = new PictureBox { Bounds = new Rectangle(S(456), S(46), S(180), S(180)), SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
        var copy = new Button { Text = "คัดลอกลิงก์", Bounds = new Rectangle(S(40), S(162), S(130), S(34)) };
        var newKey = new Button { Text = "เปลี่ยนรหัสลิงก์", Bounds = new Rectangle(S(176), S(162), S(150), S(34)) };
        var firewall = new Button { Text = "อนุญาตใน Windows Firewall", Bounds = new Rectangle(S(40), S(200), S(286), S(34)) };
        pTab.Controls.AddRange([tablet, portLabel, port, links, linkQr, copy, newKey, firewall,
            Hint("1. ต่อแท็บเล็ตกับ Wi-Fi วงเดียวกับเครื่องนี้ แล้วสแกน QR ทางขวาด้วยกล้อง หรือพิมพ์ลิงก์ใน Safari / Chrome\n" +
                 "2. iPad: ปุ่มแชร์ → เพิ่มไปยังหน้าจอโฮม · Android: ⋮ → เพิ่มไปยังหน้าจอหลัก (เปิดเต็มจอ)\n" +
                 "3. ตั้งไม่ให้แท็บเล็ตล็อกจอเอง และเสียบชาร์จไว้ · จุดเขียวมุมขวาล่าง = เชื่อมต่ออยู่\n" +
                 "ครั้งแรกที่เปิด Windows อาจถามเรื่อง Firewall ให้อนุญาต Private networks หรือกดปุ่มด้านบน (ต้องใช้สิทธิ์ admin)\n" +
                 "ลิงก์มีรหัสอยู่ คนที่ไม่มีลิงก์เปิดดูไม่ได้ · ถ้าลิงก์หลุดไปที่อื่นให้กดเปลี่ยนรหัสลิงก์ แล้วเปิดใหม่ที่แท็บเล็ต", S(244), S(156))]);
        void ShowLinks()
        {
            var l = TabletServer.Links((int)port.Value, key);
            links.Text = l.Count == 0 ? "ไม่พบเครือข่าย — ต่อ Wi-Fi หรือสาย LAN ก่อน" : string.Join(Environment.NewLine, l);
            linkQr.Image?.Dispose();
            linkQr.Image = l.Count > 0 ? QrBitmap(l[0], S(180)) : null;
            port.Enabled = links.Enabled = copy.Enabled = newKey.Enabled = firewall.Enabled = linkQr.Enabled = tablet.Checked;
            linkQr.Visible = tablet.Checked && l.Count > 0;
        }
        tablet.CheckedChanged += (_, _) => ShowLinks();
        port.ValueChanged += (_, _) => ShowLinks();
        copy.Click += (_, _) => { try { Clipboard.SetText(links.Text); } catch { } };
        newKey.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "เปลี่ยนรหัสลิงก์แล้ว แท็บเล็ตที่เปิดลิงก์เดิมจะใช้ไม่ได้ ต้องเปิดลิงก์ใหม่\nเปลี่ยน?", AppInfo.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            key = TabletServer.NewKey();
            ShowLinks();
        };
        firewall.Click += (_, _) =>
        {
            int pp = (int)port.Value;
            var cmd = $"/c netsh advfirewall firewall delete rule name=\"{AppInfo.Name} tablet\" >nul & netsh advfirewall firewall add rule name=\"{AppInfo.Name} tablet\" dir=in action=allow protocol=TCP localport={pp} profile=private,domain";
            try
            {
                using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", cmd) { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden });
                proc?.WaitForExit(15000);
                MessageBox.Show(this, proc?.ExitCode == 0 ? "เพิ่มกฎ Firewall สำหรับพอร์ต " + pp + " แล้ว (Private / Domain network)" : "เพิ่มกฎ Firewall ไม่สำเร็จ", AppInfo.Title);
            }
            catch (Exception ex) { MessageBox.Show(this, "ไม่ได้เพิ่มกฎ Firewall: " + ex.Message, AppInfo.Title); }
        };
        ShowLinks();

        // ---- 5. Printer ----
        var pPrint = Page("เครื่องพิมพ์");
        var printers = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(L, S(44), S(470), S(30)) };
        printers.Items.Add("(ไม่พิมพ์)");
        foreach (var pn in SlipPrinter.Printers()) printers.Items.Add(pn);
        if (cfg.PrinterName != "" && !printers.Items.Contains(cfg.PrinterName)) printers.Items.Add(cfg.PrinterName);
        printers.SelectedIndex = cfg.PrinterName == "" ? 0 : printers.Items.IndexOf(cfg.PrinterName);
        var paper = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(S(140), S(84), S(200), S(30)) };
        paper.Items.AddRange(["80 มม.", "58 มม."]);
        paper.SelectedIndex = cfg.PaperWidth == 58 ? 1 : 0;
        var footerBox = new TextBox { Text = cfg.SlipFooter, PlaceholderText = "เช่น ขอบคุณที่ใช้บริการ", MaxLength = 80, Bounds = new Rectangle(S(140), S(124), S(346), S(28)) };
        var testPrint = new Button { Text = "ทดสอบพิมพ์", Bounds = new Rectangle(S(496), S(42), S(140), S(34)) };
        var printState = new Label { Bounds = new Rectangle(L, S(164), W, S(44)) };
        pPrint.Controls.AddRange([
            new Label { Text = "เครื่องพิมพ์สลิป (เครื่องพิมพ์ใน Windows)", Font = F(11, FontStyle.Bold), Bounds = new Rectangle(L, S(12), W, S(26)) },
            printers, testPrint,
            new Label { Text = "ขนาดกระดาษ", Bounds = new Rectangle(L, S(84), S(120), S(30)), TextAlign = ContentAlignment.MiddleLeft }, paper,
            new Label { Text = "บรรทัดท้าย", Bounds = new Rectangle(L, S(124), S(120), S(28)), TextAlign = ContentAlignment.MiddleLeft }, footerBox,
            printState,
            Hint("ใช้ได้กับเครื่องพิมพ์ใบเสร็จ (thermal) ที่ลงไดรเวอร์ Windows แล้ว ต้องพิมพ์หน้า Test Page จาก Windows ได้ก่อน\n" +
                 "หน้าต่าง QR มีปุ่ม พิมพ์ QR (P) และ พิมพ์รายการ+QR (W) · ไม่พิมพ์เอง ลูกค้าที่สแกนจากหน้าจอไม่ต้องใช้กระดาษ\n" +
                 "พิมพ์รายการ+QR ต้องตั้งโฟลเดอร์ข้อมูล Express และใช้ได้กับบิลขาย", S(212), S(80))]);
        testPrint.Click += async (_, _) =>
        {
            var pn = printers.SelectedIndex > 0 ? (string)printers.SelectedItem! : "";
            if (pn == "") { printState.ForeColor = Red; printState.Text = "เลือกเครื่องพิมพ์ก่อน"; return; }
            testPrint.Enabled = false;
            printState.ForeColor = Color.Black;
            printState.Text = "กำลังพิมพ์...";
            try
            {
                var sample = new Account { Name = "ตัวอย่างสลิป (ไม่ใช่ QR รับเงิน)", Detail = "ธนาคารตัวอย่าง 000-0-00000-0" };
                var b = ExpressData.Sample();
                var rows = Slip.Build(sample, b.Net, b.DocNo, b, DateTime.Now, footerBox.Text);
                int mm = paper.SelectedIndex == 1 ? 58 : 80;
                await Task.Run(() => SlipPrinter.Print(pn, mm, rows, CustomerView.SamplePayload));
                printState.ForeColor = Green;
                printState.Text = "✓ ส่งไปที่ " + pn + " แล้ว";
            }
            catch (Exception ex) { printState.ForeColor = Red; printState.Text = "✗ " + ex.Message; }
            testPrint.Enabled = true;
        };

        // ---- 6. General ----
        var pGen = Page("ทั่วไป");
        var auto = new CheckBox
        {
            Text = "เปิดโปรแกรมเองเมื่อเข้า Windows" + (Autostart.PointsElsewhere ? " (ตอนนี้ชี้ไปที่ไฟล์อื่น — กดบันทึกเพื่อใช้ไฟล์นี้)" : ""),
            Checked = Autostart.IsOn || !cfg.IsSet, // a new PC: on
            Bounds = new Rectangle(L, S(14), W, S(30)),
        };
        var logBtn = new Button { Text = "เปิดโฟลเดอร์การตั้งค่าและ log", Bounds = new Rectangle(L, S(140), S(300), S(36)) };
        logBtn.Click += (_, _) =>
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(Config.FilePath)!); System.Diagnostics.Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(Config.FilePath) + "\"")?.Dispose(); }
            catch { }
        };
        pGen.Controls.AddRange([auto,
            Hint("ปุ่มลัดสร้าง QR: Ctrl+Alt+Q ที่หน้าขายเงินสด ขายเงินเชื่อ หรือใบวางบิลของ Express (บันทึกหรือกด ESC ออกจากการแก้ไขก่อน)\n" +
                 "ถ้า Express รันแบบ Run as administrator โปรแกรมนี้ต้องรันแบบ administrator ด้วย", S(50), S(60)),
            Hint("การตั้งค่าเก็บที่ " + Config.FilePath, S(110), S(26)), logBtn,
            Hint(AppInfo.Title + " · โอเพนซอร์ส MIT · ไม่ส่งข้อมูลออกนอกเครื่อง ยกเว้นหน้าจอลูกค้าที่แท็บเล็ตในร้านเปิด", S(190), S(44))]);

        var result = new Label { Bounds = new Rectangle(S(12), S(512), S(360), S(56)), ForeColor = Red };
        var save = new Button { Text = "บันทึก", Bounds = new Rectangle(S(380), S(518), S(140), S(44)), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "ยกเลิก", Bounds = new Rectangle(S(530), S(518), S(140), S(44)), DialogResult = DialogResult.Cancel };
        Controls.AddRange([tabs, result, save, cancel]);
        AcceptButton = save;
        CancelButton = cancel;

        void Enable()
        {
            bool any = list.SelectedIndex >= 0;
            edit.Enabled = remove.Enabled = star.Enabled = testQr.Enabled = any;
            screens.Enabled = identify.Enabled = cust.Checked;
        }
        list.SelectedIndexChanged += (_, _) => Enable();
        cust.CheckedChanged += (_, _) => Enable();
        Fill(accounts.Count > 0 ? Math.Clamp(def, 0, accounts.Count - 1) : -1);
        Enable();

        add.Click += (_, _) =>
        {
            using var f = new AccountForm(new Account());
            if (f.ShowDialog(this) != DialogResult.OK) return;
            accounts.Add(f.Result);
            if (accounts.Count == 1) def = 0;
            Fill(accounts.Count - 1);
        };
        void Edit()
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            using var f = new AccountForm(accounts[i]);
            if (f.ShowDialog(this) != DialogResult.OK) return;
            accounts[i] = f.Result;
            Fill(i);
        }
        edit.Click += (_, _) => Edit();
        list.DoubleClick += (_, _) => Edit();
        remove.Click += (_, _) =>
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            if (MessageBox.Show(this, "ลบบัญชี " + accounts[i].Name + "?", AppInfo.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            accounts.RemoveAt(i);
            if (def == i) def = 0;
            else if (def > i) def--;
            Fill(Math.Min(i, accounts.Count - 1));
        };
        star.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            def = list.SelectedIndex;
            Fill(def);
        };
        testQr.Click += (_, _) =>
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            var a = accounts[i];
            using var f = new QrForm(PromptPay.Payload(a.PromptPayId, 1m), a, 1m, test: true);
            f.ShowDialog(this);
        };
        browse.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { Description = "เลือกโฟลเดอร์ข้อมูลบริษัทใน Express (ที่มีไฟล์ STCRD.DBF)", UseDescriptionForTitle = true };
            if (folder.Text.Trim() != "" && Directory.Exists(folder.Text.Trim())) d.InitialDirectory = folder.Text.Trim();
            if (d.ShowDialog(this) == DialogResult.OK) { folder.Text = d.SelectedPath; CheckFolder(); }
        };
        Screen? Picked() => screens.SelectedIndex >= 1 && screens.SelectedIndex <= extra.Count ? extra[screens.SelectedIndex - 1] : extra.FirstOrDefault();
        identify.Click += (_, _) =>
        {
            var sc = Picked();
            if (sc == null) { screenHint.ForeColor = Red; screenHint.Text = "ไม่พบจอเสริม — ตรวจว่าเสียบจอแล้ว และตั้ง Windows เป็น Extend (Win+P)"; return; }
            CustomerView.Identify(sc);
        };

        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK) return;
            if (accounts.Count == 0)
            {
                tabs.SelectedTab = pAcc;
                result.Text = "✗ เพิ่มบัญชีรับเงินอย่างน้อย 1 บัญชีก่อน";
                e.Cancel = true;
                return;
            }
            var dir = folder.Text.Trim().Trim('"');
            if (dir != "" && !ExpressData.LooksLikeData(dir))
            {
                tabs.SelectedTab = pData;
                if (MessageBox.Show(this, "ไม่พบไฟล์ STCRD.DBF ในโฟลเดอร์นี้หรือโฟลเดอร์ย่อย:\n" + dir + "\n\nจะแสดงและพิมพ์รายการสินค้าไม่ได้ (QR ยังใช้ได้ตามปกติ)\nบันทึกต่อ?",
                                    AppInfo.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }
            cfg.Accounts = accounts;
            cfg.DefaultAccount = Math.Clamp(def, 0, accounts.Count - 1);
            cfg.ExpressFolder = dir;
            cfg.ShowItems = items.Checked;
            cfg.CustomerScreen = cust.Checked;
            // Keep a chosen screen that is not plugged in now (last item).
            if (screens.SelectedIndex == 0) cfg.CustomerScreenId = "";
            else if (screens.SelectedIndex <= extra.Count) cfg.CustomerScreenId = extra[screens.SelectedIndex - 1].DeviceName;
            cfg.Tablet = tablet.Checked;
            cfg.TabletPort = (int)port.Value;
            cfg.TabletKey = key;
            cfg.PrinterName = printers.SelectedIndex > 0 ? (string)printers.SelectedItem! : "";
            cfg.PaperWidth = paper.SelectedIndex == 1 ? 58 : 80;
            cfg.SlipFooter = footerBox.Text.Trim();
            try { cfg.Save(); }
            catch (Exception ex)
            {
                result.Text = "✗ บันทึกไม่ได้: " + ex.Message;
                e.Cancel = true;
                return;
            }
            try { Autostart.Set(auto.Checked); }
            catch (Exception ex) { Ui.Message("บันทึกการตั้งค่าแล้ว แต่ตั้งให้เปิดเองเมื่อเข้า Windows ไม่ได้: " + ex.Message); }
        };
        FormClosed += (_, _) => linkQr.Image?.Dispose();
    }

    void Fill(int select)
    {
        list.BeginUpdate();
        list.Items.Clear();
        for (int i = 0; i < accounts.Count; i++)
            list.Items.Add((i == def ? "★ " : "    ") + (i + 1) + ". " + accounts[i]);
        list.EndUpdate();
        if (select >= 0 && select < accounts.Count) list.SelectedIndex = select;
    }
}

// One account: the name, the account detail and the PromptPay ID, checked
// before it is kept.
sealed class AccountForm : Form
{
    public Account Result { get; private set; } = new();

    public AccountForm(Account a)
    {
        Text = AppInfo.Title + " — บัญชีรับเงิน";
        Place(this);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        Font = F(11);
        ClientSize = new Size(S(560), S(372));
        int L = S(20), W = S(520);

        var l1 = new Label { Text = "ชื่อที่แสดง (เช่น ชื่อร้าน หรือชื่อบัญชี)", Bounds = new Rectangle(L, S(16), W, S(24)) };
        var name = new TextBox { Text = a.Name, Bounds = new Rectangle(L, S(42), W, S(28)), MaxLength = 80 };
        var l2 = new Label { Text = "รายละเอียดบัญชี (ไม่บังคับ แสดงบนจอเท่านั้น เช่น ธนาคาร … เลขที่บัญชี …)", Bounds = new Rectangle(L, S(82), W, S(24)) };
        var detail = new TextBox { Text = a.Detail, Bounds = new Rectangle(L, S(108), W, S(28)), MaxLength = 120 };
        var l3 = new Label { Text = "พร้อมเพย์ (เบอร์มือถือ 10 หลัก / เลขผู้เสียภาษีหรือบัตรประชาชน 13 หลัก / e-Wallet 15 หลัก)", Bounds = new Rectangle(L, S(148), W, S(44)) };
        var id = new TextBox { Text = a.PromptPayId, Bounds = new Rectangle(L, S(194), S(300), S(28)), MaxLength = 20 };
        var kind = new Label { Bounds = new Rectangle(S(330), S(194), S(210), S(28)), ForeColor = Color.DimGray, TextAlign = ContentAlignment.MiddleLeft };
        var note = new Label
        {
            Text = "เงินเข้าบัญชีที่ผูกกับพร้อมเพย์นี้ที่ธนาคาร ไม่ใช่เลขบัญชีที่พิมพ์ด้านบน · หลังบันทึกให้กด \"ทดสอบสแกน QR 1 บาท\" ตรวจชื่อบัญชีผู้รับ",
            ForeColor = Color.FromArgb(180, 83, 9), Font = F(9), Bounds = new Rectangle(L, S(230), W, S(40)),
        };
        var error = new Label { Bounds = new Rectangle(L, S(272), W, S(28)), ForeColor = Red };
        var ok = new Button { Text = "ตกลง", Bounds = new Rectangle(S(260), S(310), S(130), S(44)), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "ยกเลิก", Bounds = new Rectangle(S(410), S(310), S(130), S(44)), DialogResult = DialogResult.Cancel };
        Controls.AddRange([l1, name, l2, detail, l3, id, kind, note, error, ok, cancel]);
        AcceptButton = ok;
        CancelButton = cancel;

        void ShowKind()
        {
            kind.Text = PromptPay.TryNormalize(id.Text, out _, out PromptPayKind k, out _)
                ? k switch { PromptPayKind.Phone => "✓ เบอร์มือถือ", PromptPayKind.TaxId => "✓ เลข 13 หลัก", _ => "✓ e-Wallet" }
                : "";
        }
        id.TextChanged += (_, _) => ShowKind();
        ShowKind();

        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK) return;
            if (name.Text.Trim() == "") { error.Text = "✗ ใส่ชื่อที่แสดง"; e.Cancel = true; return; }
            if (!PromptPay.TryNormalize(id.Text, out var digits, out PromptPayKind _, out var why)) { error.Text = "✗ " + why; e.Cancel = true; return; }
            Result = new Account { Name = name.Text.Trim(), Detail = detail.Text.Trim(), PromptPayId = digits };
        };
    }
}
