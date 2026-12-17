using static NgernKao.Ui;

namespace NgernKao;

// The accounts that receive money, the Express data folder (optional, for the
// items beside the QR), the customer screen and start with Windows.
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
        ClientSize = new Size(S(640), S(664));
        int W = S(600), L = S(20);

        // Accounts.
        var accLabel = new Label { Text = "บัญชีรับเงิน (★ = เลือกไว้ก่อนในหน้ายืนยันยอด)", Font = F(11, FontStyle.Bold), Bounds = new Rectangle(L, S(14), W, S(24)) };
        list = new ListBox { Bounds = new Rectangle(L, S(42), S(450), S(132)), IntegralHeight = false };
        var add = new Button { Text = "เพิ่ม...", Bounds = new Rectangle(S(480), S(42), S(140), S(32)) };
        var edit = new Button { Text = "แก้ไข...", Bounds = new Rectangle(S(480), S(76), S(140), S(32)) };
        var remove = new Button { Text = "ลบ", Bounds = new Rectangle(S(480), S(110), S(140), S(32)) };
        var star = new Button { Text = "★ ค่าเริ่มต้น", Bounds = new Rectangle(S(480), S(144), S(140), S(32)) };
        var testQr = new Button { Text = "ทดสอบสแกน QR 1 บาท", Bounds = new Rectangle(L, S(180), S(220), S(34)) };
        var testHint = new Label { Text = "สแกนด้วยแอปธนาคาร ตรวจชื่อบัญชีผู้รับ แล้วยกเลิก (ไม่ต้องโอนจริง)", ForeColor = Color.DimGray, Font = F(9), Bounds = new Rectangle(S(248), S(180), S(372), S(34)), TextAlign = ContentAlignment.MiddleLeft };

        // Express data folder: only for the items beside the QR.
        var dataLabel = new Label { Text = "โฟลเดอร์ข้อมูลบริษัทใน Express (ไม่บังคับ: ใช้แสดงรายการสินค้าบนจอลูกค้า)", Font = F(11, FontStyle.Bold), Bounds = new Rectangle(L, S(228), W, S(24)) };
        var folder = new TextBox { Text = cfg.ExpressFolder, PlaceholderText = "ตัวอย่าง " + Config.ExampleExpressFolder, Bounds = new Rectangle(L, S(256), S(450), S(28)) };
        var browse = new Button { Text = "เลือก...", Bounds = new Rectangle(S(480), S(254), S(140), S(32)) };
        var folderHint = new Label
        {
            Text = "โฟลเดอร์ที่มีไฟล์ STCRD.DBF เช่น " + Config.ExampleExpressFolder + " หรือบน share เช่น \\\\SERVER\\EXPRESS\\DATA\\COMPANY69 · เปิดอ่านอย่างเดียว ไม่แก้ข้อมูล Express",
            ForeColor = Color.DimGray, Font = F(9), Bounds = new Rectangle(L, S(288), W, S(36)),
        };

        // Customer screen.
        var cust = new CheckBox { Text = "แสดง QR ให้ลูกค้าบนจอเสริม (ถ้ามี)", Checked = cfg.CustomerScreen, Bounds = new Rectangle(L, S(332), W, S(30)) };
        var screens = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(S(44), S(366), S(400), S(30)) };
        var identify = new Button { Text = "ทดสอบจอ", Bounds = new Rectangle(S(454), S(364), S(166), S(34)) };
        var screenHint = new Label { Bounds = new Rectangle(S(44), S(400), S(576), S(40)), ForeColor = Color.DimGray, Font = F(9) };
        var extra = CustomerScreen.Extra();
        screens.Items.Add("อัตโนมัติ (จอเสริมจอใดก็ได้)");
        foreach (var sc in extra) screens.Items.Add(CustomerScreen.Describe(sc));
        if (cfg.CustomerScreenId != "" && !extra.Exists(sc => sc.DeviceName == cfg.CustomerScreenId))
            screens.Items.Add(cfg.CustomerScreenId.Replace(@"\\.\", "") + " (ตอนนี้ไม่ได้เสียบ)");
        int chosen = extra.FindIndex(sc => sc.DeviceName == cfg.CustomerScreenId);
        screens.SelectedIndex = cfg.CustomerScreenId == "" ? 0 : chosen >= 0 ? chosen + 1 : screens.Items.Count - 1;
        screenHint.Text = extra.Count == 0
            ? "ตอนนี้ไม่พบจอเสริม — QR แสดงที่จอหลัก (เสียบจอแล้วตั้ง Windows เป็น Extend: กด Win+P → Extend)"
            : "พบจอเสริม " + extra.Count + " จอ · เมื่อไม่มีจอเสริม QR แสดงที่จอหลัก";
        var items = new CheckBox { Text = "แสดงรายการสินค้าข้าง QR (บิลขาย ต้องตั้งโฟลเดอร์ข้อมูล Express)", Checked = cfg.ShowItems, Bounds = new Rectangle(S(44), S(442), S(576), S(30)) };

        var auto = new CheckBox
        {
            Text = "เปิดโปรแกรมเองเมื่อเข้า Windows" + (Autostart.PointsElsewhere ? " (ตอนนี้ชี้ไปที่ไฟล์อื่น — กดบันทึกเพื่อใช้ไฟล์นี้)" : ""),
            Checked = Autostart.IsOn || !cfg.IsSet, // a new PC: on
            Bounds = new Rectangle(L, S(484), W, S(30)),
        };
        var keyHint = new Label { Text = "ปุ่มลัดสร้าง QR: Ctrl+Alt+Q ที่หน้าขายเงินสด ขายเงินเชื่อ หรือใบวางบิลของ Express (บันทึกหรือกด ESC ออกจากการแก้ไขก่อน)", ForeColor = Color.DimGray, Font = F(9), Bounds = new Rectangle(L, S(518), W, S(36)) };
        var result = new Label { Bounds = new Rectangle(L, S(556), W, S(44)), ForeColor = Red };
        var save = new Button { Text = "บันทึก", Bounds = new Rectangle(S(320), S(604), S(140), S(44)), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "ยกเลิก", Bounds = new Rectangle(S(480), S(604), S(140), S(44)), DialogResult = DialogResult.Cancel };
        Controls.AddRange([accLabel, list, add, edit, remove, star, testQr, testHint, dataLabel, folder, browse, folderHint,
                           cust, screens, identify, screenHint, items, auto, keyHint, result, save, cancel]);
        AcceptButton = save;
        CancelButton = cancel;

        void Enable()
        {
            bool any = list.SelectedIndex >= 0;
            edit.Enabled = remove.Enabled = star.Enabled = testQr.Enabled = any;
            screens.Enabled = identify.Enabled = items.Enabled = cust.Checked;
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
            if (d.ShowDialog(this) == DialogResult.OK) folder.Text = d.SelectedPath;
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
                result.Text = "✗ เพิ่มบัญชีรับเงินอย่างน้อย 1 บัญชีก่อน";
                e.Cancel = true;
                return;
            }
            var dir = folder.Text.Trim().Trim('"');
            if (dir != "" && !ExpressData.LooksLikeData(dir) &&
                MessageBox.Show(this, "ไม่พบไฟล์ STCRD.DBF ในโฟลเดอร์นี้หรือโฟลเดอร์ย่อย:\n" + dir + "\n\nจะแสดงรายการสินค้าไม่ได้ (QR ยังใช้ได้ตามปกติ)\nบันทึกต่อ?",
                                AppInfo.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            cfg.Accounts = accounts;
            cfg.DefaultAccount = Math.Clamp(def, 0, accounts.Count - 1);
            cfg.ExpressFolder = dir;
            cfg.CustomerScreen = cust.Checked;
            cfg.ShowItems = items.Checked;
            // Keep a chosen screen that is not plugged in now (last item).
            if (screens.SelectedIndex == 0) cfg.CustomerScreenId = "";
            else if (screens.SelectedIndex <= extra.Count) cfg.CustomerScreenId = extra[screens.SelectedIndex - 1].DeviceName;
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
            kind.Text = PromptPay.TryNormalize(id.Text, out _, out var k, out _)
                ? k switch { PromptPayKind.Phone => "✓ เบอร์มือถือ", PromptPayKind.TaxId => "✓ เลข 13 หลัก", _ => "✓ e-Wallet" }
                : "";
        }
        id.TextChanged += (_, _) => ShowKind();
        ShowKind();

        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK) return;
            if (name.Text.Trim() == "") { error.Text = "✗ ใส่ชื่อที่แสดง"; e.Cancel = true; return; }
            if (!PromptPay.TryNormalize(id.Text, out var digits, out _, out var why)) { error.Text = "✗ " + why; e.Cancel = true; return; }
            Result = new Account { Name = name.Text.Trim(), Detail = detail.Text.Trim(), PromptPayId = digits };
        };
    }
}
