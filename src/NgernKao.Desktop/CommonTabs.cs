using static NgernKao.Ui;

namespace NgernKao;

// The settings tabs that NgernKao and NgernKaoClient share: Express data,
// extra screen, slip printer and general (start with Windows). Each program
// adds its own tabs before these.
public sealed class CommonTabs
{
    readonly TextBox folder;
    readonly CheckBox items, cust;
    readonly ComboBox screens, printers, paper, hotkey;
    readonly CheckBox updates;
    readonly TextBox footer;
    readonly List<Screen> extra;

    public TabPage DataPage { get; }
    readonly bool dataTab;

    // dataTab false: no Express data tab (a cashier PC: the owner sets the folder on NgernKaoServer).
    public CommonTabs(TabControl tabs, LocalSettings cfg, bool newPc, string generalNote = "", bool dataTab = true)
    {
        this.dataTab = dataTab;
        int L = S(16), W = S(620);
        TabPage Page(string name) { var t = new TabPage(name) { BackColor = Color.White, UseVisualStyleBackColor = true }; tabs.TabPages.Add(t); return t; }
        Label Hint(string text, int y, int h, int x = -1, int w = -1) =>
            new() { Text = text, ForeColor = Color.DimGray, Font = F(9), Bounds = new Rectangle(x < 0 ? L : x, y, w < 0 ? W : w, h) };

        // ---- Express data ----
        var pData = DataPage = dataTab ? Page("ข้อมูล Express") : new TabPage("ข้อมูล Express");
        folder = new TextBox { Text = cfg.ExpressFolder, PlaceholderText = "ตัวอย่าง " + LocalSettings.ExampleExpressFolder, Bounds = new Rectangle(L, S(44), S(470), S(28)) };
        var browse = new Button { Text = "เลือก...", Bounds = new Rectangle(S(496), S(42), S(140), S(32)) };
        var folderState = new Label { Bounds = new Rectangle(L, S(78), W, S(26)) };
        items = new CheckBox { Text = "แสดงรายการสินค้าข้าง QR บนจอลูกค้า (บิลขาย)", Checked = cfg.ShowItems, Bounds = new Rectangle(L, S(190), W, S(30)) };
        pData.Controls.AddRange([
            new Label { Text = "โฟลเดอร์ข้อมูลบริษัทใน Express (ไม่บังคับ)", Font = F(11, FontStyle.Bold), Bounds = new Rectangle(L, S(12), W, S(26)) },
            folder, browse, folderState,
            Hint("โฟลเดอร์ที่มีไฟล์ STCRD.DBF เช่น " + LocalSettings.ExampleExpressFolder + " หรือบน share เช่น \\\\SERVER\\EXPRESS\\DATA\\COMPANY69\n" +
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
        browse.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { Description = "เลือกโฟลเดอร์ข้อมูลบริษัทใน Express (ที่มีไฟล์ STCRD.DBF)", UseDescriptionForTitle = true };
            if (folder.Text.Trim() != "" && Directory.Exists(folder.Text.Trim())) d.InitialDirectory = folder.Text.Trim();
            if (d.ShowDialog(tabs.FindForm()) == DialogResult.OK) { folder.Text = d.SelectedPath; CheckFolder(); }
        };

        // ---- extra screen ----
        var pScreen = Page("จอเสริม");
        cust = new CheckBox { Text = "แสดง QR ให้ลูกค้าบนจอเสริม (ถ้ามี)", Checked = cfg.CustomerScreen, Bounds = new Rectangle(L, S(14), W, S(30)) };
        screens = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(S(40), S(50), S(420), S(30)) };
        var identify = new Button { Text = "ทดสอบจอ", Bounds = new Rectangle(S(470), S(48), S(166), S(34)) };
        var screenHint = Hint("", S(88), S(44), S(40), S(596));
        extra = CustomerScreen.All();
        screens.Items.Add("อัตโนมัติ (จอที่ไม่มี Express)");
        foreach (var sc in extra) screens.Items.Add(CustomerScreen.Describe(sc));
        if (cfg.CustomerScreenId != "" && !extra.Exists(sc => sc.DeviceName == cfg.CustomerScreenId))
            screens.Items.Add(cfg.CustomerScreenId.Replace(@"\\.\", "") + " (ตอนนี้ไม่ได้เสียบ)");
        int chosen = extra.FindIndex(sc => sc.DeviceName == cfg.CustomerScreenId);
        screens.SelectedIndex = cfg.CustomerScreenId == "" ? 0 : chosen >= 0 ? chosen + 1 : screens.Items.Count - 1;
        screenHint.Text = extra.Count < 2
            ? "ตอนนี้ Windows เห็นจอเดียว — QR แสดงที่จอแคชเชียร์ (เสียบจอแล้วตั้ง Windows เป็น Extend: กด Win+P → Extend · จอ DisplayPort ที่ปิดหรือพักจอ Windows จะมองไม่เห็น)"
            : "พบ " + extra.Count + " จอ · กดทดสอบจอเพื่อดูว่าจอไหนคือจอลูกค้า จอลูกค้าเป็นจอหลัก (จอหลัก) ก็เลือกได้ · เสียบ/ถอดจอระหว่างวันได้";
        pScreen.Controls.AddRange([cust, screens, identify, screenHint,
            Hint("จอเสริมแสดง QR เต็มจอ (และรายการสินค้าเมื่อตั้งโฟลเดอร์ข้อมูล Express) ไม่มีปุ่ม ไม่แย่งคีย์บอร์ดจากแคชเชียร์", S(140), S(44))]);
        void EnableScreens() => screens.Enabled = identify.Enabled = cust.Checked;
        cust.CheckedChanged += (_, _) => EnableScreens();
        EnableScreens();
        identify.Click += (_, _) =>
        {
            var sc = screens.SelectedIndex >= 1 && screens.SelectedIndex <= extra.Count ? extra[screens.SelectedIndex - 1]
                : extra.Count >= 2 ? CustomerScreen.Find(new LocalSettings { CustomerScreen = true }, tabs.FindForm()?.Handle ?? IntPtr.Zero) : null;
            if (sc == null) { screenHint.ForeColor = Red; screenHint.Text = "Windows เห็นจอเดียว — ตรวจว่าเสียบจอและเปิดจออยู่ และตั้ง Windows เป็น Extend (Win+P)"; return; }
            CustomerView.Identify(sc);
        };

        // ---- printer ----
        var pPrint = Page("เครื่องพิมพ์");
        printers = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(L, S(44), S(470), S(30)) };
        printers.Items.Add("(ไม่พิมพ์)");
        foreach (var pn in SlipPrinter.Printers()) printers.Items.Add(pn);
        if (cfg.PrinterName != "" && !printers.Items.Contains(cfg.PrinterName)) printers.Items.Add(cfg.PrinterName);
        printers.SelectedIndex = cfg.PrinterName == "" ? 0 : printers.Items.IndexOf(cfg.PrinterName);
        paper = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(S(140), S(84), S(200), S(30)) };
        paper.Items.AddRange(["80 มม.", "58 มม."]);
        paper.SelectedIndex = cfg.PaperWidth == 58 ? 1 : 0;
        footer = new TextBox { Text = cfg.SlipFooter, PlaceholderText = "เช่น ขอบคุณที่ใช้บริการ", MaxLength = 80, Bounds = new Rectangle(S(140), S(124), S(346), S(28)) };
        var testPrint = new Button { Text = "ทดสอบพิมพ์", Bounds = new Rectangle(S(496), S(42), S(140), S(34)) };
        var printState = new Label { Bounds = new Rectangle(L, S(164), W, S(44)) };
        pPrint.Controls.AddRange([
            new Label { Text = "เครื่องพิมพ์สลิป (เครื่องพิมพ์ใน Windows)", Font = F(11, FontStyle.Bold), Bounds = new Rectangle(L, S(12), W, S(26)) },
            printers, testPrint,
            new Label { Text = "ขนาดกระดาษ", Bounds = new Rectangle(L, S(84), S(120), S(30)), TextAlign = ContentAlignment.MiddleLeft }, paper,
            new Label { Text = "บรรทัดท้าย", Bounds = new Rectangle(L, S(124), S(120), S(28)), TextAlign = ContentAlignment.MiddleLeft }, footer,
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
                var rows = Slip.Build(sample, b.Net, b.DocNo, b, DateTime.Now, footer.Text);
                int mm = paper.SelectedIndex == 1 ? 58 : 80;
                await Task.Run(() => SlipPrinter.Print(pn, mm, rows, CustomerView.SamplePayload));
                printState.ForeColor = Green;
                printState.Text = "✓ ส่งไปที่ " + pn + " แล้ว";
            }
            catch (Exception ex) { printState.ForeColor = Red; printState.Text = "✗ " + ex.Message; }
            testPrint.Enabled = true;
        };

        // ---- general ----
        var pGen = Page("ทั่วไป");
        var logBtn = new Button { Text = "เปิดโฟลเดอร์การตั้งค่าและ log", Bounds = new Rectangle(L, S(232), S(300), S(36)) };
        hotkey = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(S(190), S(52), S(200), S(30)) };
        hotkey.Items.AddRange(HotkeyWindow.Choices);
        hotkey.SelectedIndex = Math.Max(0, Array.IndexOf(HotkeyWindow.Choices, cfg.Hotkey));
        updates = new CheckBox { Text = "แจ้งเมื่อมีรุ่นใหม่ (ดูที่ GitHub วันละครั้ง ไม่ดาวน์โหลดหรือติดตั้งเอง)", Checked = cfg.CheckUpdates, Bounds = new Rectangle(L, S(158), W, S(30)) };
        logBtn.Click += (_, _) =>
        {
            try { Directory.CreateDirectory(AppInfo.DataDir); System.Diagnostics.Process.Start("explorer.exe", "\"" + AppInfo.DataDir + "\"")?.Dispose(); }
            catch { }
        };
        pGen.Controls.AddRange([
            new Label { Text = Autostart.IsOn ? "✓ เปิดโปรแกรมเองเมื่อเข้า Windows (ตั้งโดยตัวติดตั้ง)" : "ไม่ได้ตั้งให้เปิดเองเมื่อเข้า Windows — ติดตั้งใหม่ด้วย NgernKao-Setup แล้วเลือก \"เปิดเองเมื่อเข้า Windows\"",
                        ForeColor = Autostart.IsOn ? Green : Color.FromArgb(180, 83, 9), Bounds = new Rectangle(L, S(14), W, S(30)) },
            new Label { Text = "ปุ่มลัดสร้าง QR", Bounds = new Rectangle(L, S(52), S(170), S(30)), TextAlign = ContentAlignment.MiddleLeft }, hotkey,
            Hint("กดที่หน้าขายเงินสด ขายเงินเชื่อ หรือใบวางบิลของ Express (บันทึกหรือกด ESC ออกจากการแก้ไขก่อน) · เปลี่ยนได้ถ้าชนกับโปรแกรมอื่น\n" +
                 "ถ้า Express รันแบบ Run as administrator โปรแกรมนี้ต้องรันแบบ administrator ด้วย", S(88), S(60)),
            updates,
            Hint("การตั้งค่าเก็บที่ " + LocalSettings.FilePath, S(198), S(26)), logBtn,
            Hint(AppInfo.Title + " · โอเพนซอร์ส MIT" + (generalNote != "" ? "\n" + generalNote : ""), S(280), S(80))]);
    }

    public string Folder => folder.Text.Trim().Trim('"');

    // Asks before keeping a folder without Express data; false = stay in the window.
    public bool Confirm(IWin32Window owner, TabControl tabs)
    {
        var dir = Folder;
        if (!dataTab || dir == "" || ExpressData.LooksLikeData(dir)) return true;
        tabs.SelectedTab = DataPage;
        return MessageBox.Show(owner, "ไม่พบไฟล์ STCRD.DBF ในโฟลเดอร์นี้หรือโฟลเดอร์ย่อย:\n" + dir + "\n\nจะแสดงและพิมพ์รายการสินค้าไม่ได้ (QR ยังใช้ได้ตามปกติ)\nบันทึกต่อ?",
                               AppInfo.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    public void ApplyTo(LocalSettings cfg)
    {
        if (dataTab)
        {
            cfg.ExpressFolder = Folder;
            cfg.ShowItems = items.Checked;
        }
        // else: the folder is set on the owner's PC; one kept here by an earlier version goes once the owner has set it
        cfg.CustomerScreen = cust.Checked;
        // Keep a chosen screen that is not plugged in now (last item).
        if (screens.SelectedIndex == 0) cfg.CustomerScreenId = "";
        else if (screens.SelectedIndex <= extra.Count) cfg.CustomerScreenId = extra[screens.SelectedIndex - 1].DeviceName;
        cfg.PrinterName = printers.SelectedIndex > 0 ? (string)printers.SelectedItem! : "";
        cfg.PaperWidth = paper.SelectedIndex == 1 ? 58 : 80;
        cfg.SlipFooter = footer.Text.Trim();
        cfg.Hotkey = (string)hotkey.SelectedItem!;
        cfg.CheckUpdates = updates.Checked;
    }
}
