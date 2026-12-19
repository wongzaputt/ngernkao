using System.Security.Cryptography;
using static NgernKao.Ui;

namespace NgernKao;

// The settings window: the receiving accounts (locked with the owner's PIN),
// the tablet, then the tabs every cashier program shares (CommonTabs).
sealed class SettingsForm : Form
{
    readonly Config cfg;
    List<Account> accounts;
    readonly List<Account> original;
    int def;
    bool locked;
    RSA? key; // set while unlocked with the PIN, for this window only
    readonly ListBox list;
    readonly Label lockState;
    readonly Button add, edit, remove, unlock, changePin, forgot;

    public SettingsForm(Config cfg)
    {
        this.cfg = cfg;
        var v = Vault.Read(cfg);
        locked = v.Locked;
        accounts = v.Accounts.Select(Copy).ToList();
        original = v.Accounts.Select(Copy).ToList();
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
        Label Hint(string text, int y, int h, int x = -1, int w = -1) =>
            new() { Text = text, ForeColor = Color.DimGray, Font = F(9), Bounds = new Rectangle(x < 0 ? L : x, y, w < 0 ? W : w, h) };

        // ---- 1. Accounts ----
        var pAcc = Page("บัญชีรับเงิน");
        var accLabel = new Label { Text = "บัญชีรับเงิน (★ = เลือกไว้ก่อนในหน้ายืนยันยอด)", Font = F(11, FontStyle.Bold), Bounds = new Rectangle(L, S(10), W, S(26)) };
        lockState = new Label { Bounds = new Rectangle(L, S(36), W, S(44)), Font = F(10) };
        list = new ListBox { Bounds = new Rectangle(L, S(84), S(460), S(170)), IntegralHeight = false };
        add = new Button { Text = "เพิ่ม...", Bounds = new Rectangle(S(490), S(84), S(146), S(34)) };
        edit = new Button { Text = "แก้ไข...", Bounds = new Rectangle(S(490), S(122), S(146), S(34)) };
        remove = new Button { Text = "ลบ", Bounds = new Rectangle(S(490), S(160), S(146), S(34)) };
        var star = new Button { Text = "★ ค่าเริ่มต้น", Bounds = new Rectangle(S(490), S(198), S(146), S(34)) };
        var testQr = new Button { Text = "ทดสอบสแกน QR 1 บาท", Bounds = new Rectangle(L, S(262), S(230), S(36)) };
        unlock = new Button { Text = "🔒 ปลดล็อกเพื่อแก้ไข...", Bounds = new Rectangle(L, S(306), S(230), S(36)) };
        changePin = new Button { Text = "เปลี่ยน PIN...", Bounds = new Rectangle(S(254), S(306), S(150), S(36)) };
        forgot = new Button { Text = "ลืม PIN...", Bounds = new Rectangle(S(412), S(306), S(130), S(36)) };
        pAcc.Controls.AddRange([accLabel, lockState, list, add, edit, remove, star, testQr, unlock, changePin, forgot,
            Hint("สแกนด้วยแอปธนาคาร ตรวจชื่อบัญชีผู้รับ แล้วยกเลิก (ไม่ต้องโอนจริง)", S(262), S(36), S(256), S(380)),
            Hint("บัญชีรับเงินล็อกด้วย PIN 6 หลักของเจ้าของ และเก็บไว้ที่ " + Path.Combine("%ProgramData%", AppInfo.Name) + " ซึ่งอัปเดตโปรแกรมหรือลบการตั้งค่าแล้วก็ยังล็อกอยู่\n" +
                 "รหัสชุดบัญชี 4 ตัวขึ้นที่หน้ายืนยันยอด หน้า QR และสลิป ถ้าเปลี่ยนไปโดยเจ้าของไม่ได้แก้ แปลว่ามีคนตั้งบัญชีใหม่ — ตรวจบันทึก QR และเงินเข้าในแอปธนาคาร", S(350), S(100))]);

        // ---- 2. Tablet ----
        var pTab = Page("แท็บเล็ต");
        var tkey = cfg.TabletKey != "" ? cfg.TabletKey : TabletServer.NewKey();
        var tablet = new CheckBox { Text = "ใช้แท็บเล็ต (iPad / Android) เป็นจอลูกค้า ผ่าน Wi-Fi ของร้าน", Checked = cfg.Tablet, Bounds = new Rectangle(L, S(12), W, S(30)) };
        var port = new NumericUpDown { Minimum = 1024, Maximum = 65535, Value = cfg.TabletPort, Bounds = new Rectangle(S(100), S(50), S(100), S(28)) };
        var links = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Bounds = new Rectangle(S(40), S(86), S(400), S(70)), Font = F(10) };
        var linkQr = new PictureBox { Bounds = new Rectangle(S(456), S(46), S(180), S(180)), SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle };
        var copy = new Button { Text = "คัดลอกลิงก์", Bounds = new Rectangle(S(40), S(162), S(130), S(34)) };
        var newKey = new Button { Text = "เปลี่ยนรหัสลิงก์", Bounds = new Rectangle(S(176), S(162), S(150), S(34)) };
        var firewall = new Button { Text = "อนุญาตใน Windows Firewall", Bounds = new Rectangle(S(40), S(200), S(286), S(34)) };
        pTab.Controls.AddRange([tablet, new Label { Text = "พอร์ต", Bounds = new Rectangle(S(40), S(50), S(60), S(28)), TextAlign = ContentAlignment.MiddleLeft }, port, links, linkQr, copy, newKey, firewall,
            Hint("1. ต่อแท็บเล็ตกับ Wi-Fi วงเดียวกับเครื่องนี้ แล้วสแกน QR ทางขวาด้วยกล้อง หรือพิมพ์ลิงก์ใน Safari / Chrome\n" +
                 "2. iPad: ปุ่มแชร์ → เพิ่มไปยังหน้าจอโฮม · Android: ⋮ → เพิ่มไปยังหน้าจอหลัก (เปิดเต็มจอ)\n" +
                 "3. ตั้งไม่ให้แท็บเล็ตล็อกจอเอง และเสียบชาร์จไว้ · จุดเขียวมุมขวาล่าง = เชื่อมต่ออยู่\n" +
                 "ครั้งแรกที่เปิด Windows อาจถามเรื่อง Firewall ให้อนุญาต Private networks หรือกดปุ่มด้านบน (ต้องใช้สิทธิ์ admin)\n" +
                 "ลิงก์มีรหัสอยู่ คนที่ไม่มีลิงก์เปิดดูไม่ได้ · ถ้าลิงก์หลุดไปที่อื่นให้กดเปลี่ยนรหัสลิงก์ แล้วเปิดใหม่ที่แท็บเล็ต", S(244), S(156))]);
        void ShowLinks()
        {
            // The shop network first: the QR is for it (a Tailscale address needs the VPN on the tablet too).
            var l = TabletServer.LinkList((int)port.Value, tkey);
            links.Text = l.Count == 0 ? "ไม่พบเครือข่าย — ต่อ Wi-Fi หรือสาย LAN ก่อน" : string.Join(Environment.NewLine, l.Select(x => x.Url + "   ← " + TabletServer.Label(x)));
            linkQr.Image?.Dispose();
            linkQr.Image = l.Count > 0 ? QrBitmap(l[0].Url, S(180)) : null;
            port.Enabled = links.Enabled = copy.Enabled = newKey.Enabled = firewall.Enabled = tablet.Checked;
            linkQr.Visible = tablet.Checked && l.Count > 0;
        }
        tablet.CheckedChanged += (_, _) => ShowLinks();
        port.ValueChanged += (_, _) => ShowLinks();
        copy.Click += (_, _) => { try { Clipboard.SetText(links.Text); } catch { } };
        newKey.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "เปลี่ยนรหัสลิงก์แล้ว แท็บเล็ตที่เปิดลิงก์เดิมจะใช้ไม่ได้ ต้องเปิดลิงก์ใหม่\nเปลี่ยน?", AppInfo.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            tkey = TabletServer.NewKey();
            ShowLinks();
        };
        firewall.Click += (_, _) => Firewall.Allow(this, (int)port.Value, AppInfo.Name + " tablet");
        ShowLinks();

        // ---- the shared tabs ----
        var common = new CommonTabs(tabs, cfg, !cfg.IsSet);

        var result = new Label { Bounds = new Rectangle(S(12), S(512), S(360), S(56)), ForeColor = Red };
        var save = new Button { Text = "บันทึก", Bounds = new Rectangle(S(380), S(518), S(140), S(44)), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "ยกเลิก", Bounds = new Rectangle(S(530), S(518), S(140), S(44)), DialogResult = DialogResult.Cancel };
        Controls.AddRange([tabs, result, save, cancel]);
        AcceptButton = save;
        CancelButton = cancel;

        list.SelectedIndexChanged += (_, _) => UpdateState();
        Fill(accounts.Count > 0 ? Math.Clamp(def, 0, accounts.Count - 1) : -1);
        if (v.Problem != "") { lockState.ForeColor = Red; lockState.Text = "⚠ " + v.Problem.Replace("\n", " "); }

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
            if (i < 0 || !edit.Enabled) return;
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
            using var f = new QrForm(Payee.Payload(a.PromptPayId, 1m), a, 1m, test: true);
            f.ShowDialog(this);
        };
        unlock.Click += (_, _) => Unlock();
        changePin.Click += (_, _) =>
        {
            if (key == null && !Unlock()) return;
            using var d = new PinDialog("PIN ใหม่", "ตั้ง PIN ใหม่ 6 หลัก (ใส่สองครั้ง)\nรหัสกู้คืนเดิมยังใช้ได้", confirm: true);
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try { Vault.ChangePin(key!, d.Value); MessageBox.Show(this, "เปลี่ยน PIN แล้ว", AppInfo.Title); }
            catch (Exception ex) { MessageBox.Show(this, "เปลี่ยน PIN ไม่ได้: " + ex.Message, AppInfo.Title); }
        };
        forgot.Click += (_, _) => Forgot();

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
            if (!common.Confirm(this, tabs)) { e.Cancel = true; return; }
            try
            {
                if (!locked)
                {
                    // The first account (or an update from 0.2): the owner sets the PIN now.
                    tabs.SelectedTab = pAcc;
                    using var d = new PinDialog("ตั้ง PIN", "ตั้ง PIN 6 หลักของเจ้าของ เพื่อล็อกบัญชีรับเงิน (ใส่สองครั้ง)\nต่อไปจะเพิ่มหรือแก้บัญชีได้เมื่อใส่ PIN นี้เท่านั้น", confirm: true);
                    if (d.ShowDialog(this) != DialogResult.OK)
                    {
                        result.Text = "✗ ต้องตั้ง PIN ก่อน จึงจะบันทึกบัญชีรับเงินได้";
                        e.Cancel = true;
                        return;
                    }
                    var code = Vault.Create(d.Value, accounts);
                    using (var rc = new RecoveryCodeForm(code)) rc.ShowDialog(this);
                    cfg.Accounts = []; // now in the vault
                    locked = true;
                }
                else if (Changed())
                {
                    if (key == null) { result.Text = "✗ ปลดล็อกด้วย PIN ก่อนแก้บัญชี"; e.Cancel = true; return; }
                    Vault.Save(accounts, key, original);
                }
                cfg.DefaultAccount = Math.Clamp(def, 0, accounts.Count - 1);
                cfg.Tablet = tablet.Checked;
                cfg.TabletPort = (int)port.Value;
                cfg.TabletKey = tkey;
                common.ApplyTo(cfg);
                cfg.Save();
            }
            catch (Exception ex)
            {
                result.Text = "✗ บันทึกไม่ได้: " + ex.Message;
                e.Cancel = true;
                return;
            }
        };
        FormClosed += (_, _) => { key?.Dispose(); linkQr.Image?.Dispose(); };
    }

    static Account Copy(Account a) => new() { Name = a.Name, Detail = a.Detail, PromptPayId = a.PromptPayId };

    bool Changed() =>
        accounts.Count != original.Count ||
        accounts.Zip(original).Any(p => p.First.Name != p.Second.Name || p.First.Detail != p.Second.Detail || p.First.PromptPayId != p.Second.PromptPayId);

    bool Unlock()
    {
        var k = LogForm.AskPin("ใส่ PIN 6 หลักของเจ้าของ เพื่อแก้บัญชีรับเงิน");
        if (k == null) return false;
        key?.Dispose();
        key = k;
        UpdateState();
        return true;
    }

    void Forgot()
    {
        var answer = MessageBox.Show(this,
            "มีรหัสกู้คืนที่จดไว้ตอนตั้ง PIN ไหม?\n\nใช่ = ใช้รหัสกู้คืนตั้ง PIN ใหม่ (บัญชีและบันทึกเดิมอยู่ครบ)\nไม่ = ล้างการล็อกและบัญชีทั้งหมดแล้วตั้งใหม่ (บันทึก QR เดิมจะเปิดอ่านไม่ได้อีก)",
            AppInfo.Title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button3);
        if (answer == DialogResult.Yes)
        {
            var wait = Vault.Wait();
            if (wait > TimeSpan.Zero) { Ui.Message("ใส่รหัสผิดหลายครั้ง รออีก " + Math.Ceiling(wait.TotalMinutes) + " นาที"); return; }
            using var d = new PinDialog("รหัสกู้คืน", "ใส่รหัสกู้คืน 20 ตัวที่จดไว้", recoveryCode: true);
            if (d.ShowDialog(this) != DialogResult.OK) return;
            var k = Vault.Unlock(d.Value, recovery: true);
            if (k == null) { Ui.Message("รหัสกู้คืนไม่ถูกต้อง"); return; }
            using var n = new PinDialog("PIN ใหม่", "ตั้ง PIN ใหม่ 6 หลัก (ใส่สองครั้ง)", confirm: true);
            if (n.ShowDialog(this) != DialogResult.OK) { k.Dispose(); return; }
            Vault.ChangePin(k, n.Value);
            Vault.Append(new { type = "pin-reset" });
            key?.Dispose();
            key = k;
            UpdateState();
            MessageBox.Show(this, "ตั้ง PIN ใหม่แล้ว", AppInfo.Title);
        }
        else if (answer == DialogResult.No)
        {
            if (MessageBox.Show(this, "ล้างการล็อกและบัญชีรับเงินทั้งหมดของเครื่องนี้?\nบันทึก QR เดิมจะถูกเก็บแยกไว้แต่เปิดอ่านไม่ได้อีก\nรหัสชุดบัญชีจะเปลี่ยน\n\nทำต่อ?",
                    AppInfo.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Vault.Reset();
            Log.Write("vault reset by " + Environment.UserName);
            key?.Dispose();
            key = null;
            locked = false;
            accounts = [];
            original.Clear();
            Fill(-1);
            lockState.ForeColor = Red;
            lockState.Text = "ล้างแล้ว — เพิ่มบัญชีรับเงิน แล้วกดบันทึกเพื่อตั้ง PIN ใหม่";
        }
    }

    void Fill(int select)
    {
        list.BeginUpdate();
        list.Items.Clear();
        for (int i = 0; i < accounts.Count; i++)
            list.Items.Add((i == def ? "★ " : "    ") + (i + 1) + ". " + accounts[i]);
        list.EndUpdate();
        if (select >= 0 && select < accounts.Count) list.SelectedIndex = select;
        UpdateState();
    }

    void UpdateState()
    {
        bool canEdit = !locked || key != null;
        bool any = list.SelectedIndex >= 0;
        add.Enabled = canEdit;
        edit.Enabled = remove.Enabled = canEdit && any;
        unlock.Visible = locked && key == null;
        changePin.Visible = forgot.Visible = locked;
        if (!locked)
        {
            if (lockState.ForeColor == Red && accounts.Count == 0) return; // just reset: keep the note
            lockState.ForeColor = Color.FromArgb(180, 83, 9);
            lockState.Text = accounts.Count > 0
                ? "⚠ ยังไม่ได้ล็อก — กดบันทึกแล้วตั้ง PIN 6 หลักของเจ้าของ เพื่อไม่ให้ใครแก้บัญชีได้"
                : "เพิ่มบัญชีรับเงิน แล้วกดบันทึก โปรแกรมจะให้ตั้ง PIN 6 หลักของเจ้าของเพื่อล็อกบัญชี";
            return;
        }
        if (lockState.ForeColor == Red && key == null) return; // the vault's problem stays shown until unlocked
        var l = Vault.Lock();
        bool changed = Changed();
        var fp = changed ? " · มีการแก้ไขที่ยังไม่ได้บันทึก" : l != null && accounts.Count > 0 ? " · รหัสชุดบัญชี " + SignedAccounts.Fingerprint(l, accounts) : "";
        lockState.ForeColor = key != null ? Green : Color.Black;
        lockState.Text = (key != null ? "🔓 ปลดล็อกแล้ว — แก้ไขได้จนกว่าจะปิดหน้านี้" : "🔒 ล็อกด้วย PIN — กดปลดล็อกก่อนเพิ่มหรือแก้บัญชี (เปลี่ยน ★ ได้เลย)") + fp;
    }
}

// One account: the name, the account detail, and where the money goes: a
// PromptPay ID, or a shop QR (K Shop and the like) pasted as text or read
// from a picture. Checked before it is kept.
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
        ClientSize = new Size(S(580), S(500));
        int L = S(20), W = S(540);

        var l1 = new Label { Text = "ชื่อที่แสดง (เช่น ชื่อร้าน หรือชื่อบัญชี)", Bounds = new Rectangle(L, S(16), W, S(24)) };
        var name = new TextBox { Text = a.Name, Bounds = new Rectangle(L, S(42), W, S(28)), MaxLength = 80 };
        var l2 = new Label { Text = "รายละเอียดบัญชี (ไม่บังคับ แสดงบนจอเท่านั้น เช่น ธนาคาร … เลขที่บัญชี …)", Bounds = new Rectangle(L, S(82), W, S(24)) };
        var detail = new TextBox { Text = a.Detail, Bounds = new Rectangle(L, S(108), W, S(28)), MaxLength = 120 };

        bool shop = Payee.IsShopQr(a.PromptPayId);
        var byId = new RadioButton { Text = "พร้อมเพย์", Checked = !shop, Bounds = new Rectangle(L, S(148), S(140), S(28)) };
        var byShop = new RadioButton { Text = "QR ร้านค้า (K Shop ฯลฯ)", Checked = shop, Bounds = new Rectangle(S(170), S(148), S(300), S(28)) };

        // PromptPay
        var l3 = new Label { Text = "เบอร์มือถือ 10 หลัก / เลขผู้เสียภาษีหรือบัตรประชาชน 13 หลัก / e-Wallet 15 หลัก", Bounds = new Rectangle(L, S(184), W, S(24)) };
        var id = new TextBox { Text = shop ? "" : a.PromptPayId, Bounds = new Rectangle(L, S(210), S(300), S(28)), MaxLength = 20 };
        var kind = new Label { Bounds = new Rectangle(S(330), S(210), S(230), S(28)), ForeColor = Color.DimGray, TextAlign = ContentAlignment.MiddleLeft };

        // Shop QR
        var l4 = new Label { Text = "เลือกรูป QR ร้านค้าที่บันทึกจากแอปธนาคาร หรือวางข้อความ QR (ขึ้นต้นด้วย 000201)", Bounds = new Rectangle(L, S(184), W, S(24)) };
        var pick = new Button { Text = "เลือกรูป QR...", Bounds = new Rectangle(L, S(210), S(170), S(32)) };
        var paste = new Button { Text = "วางรูปจากคลิปบอร์ด", Bounds = new Rectangle(S(200), S(210), S(190), S(32)) };
        var text = new TextBox { Text = shop ? a.PromptPayId : "", Multiline = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 9F), Bounds = new Rectangle(L, S(248), W, S(56)), MaxLength = 512 };
        var summary = new Label { Bounds = new Rectangle(L, S(306), W, S(46)), ForeColor = Color.DimGray };

        var note = new Label { ForeColor = Color.FromArgb(180, 83, 9), Font = F(9), Bounds = new Rectangle(L, S(356), W, S(48)) };
        var error = new Label { Bounds = new Rectangle(L, S(404), W, S(28)), ForeColor = Red };
        var ok = new Button { Text = "ตกลง", Bounds = new Rectangle(S(280), S(440), S(130), S(44)), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "ยกเลิก", Bounds = new Rectangle(S(430), S(440), S(130), S(44)), DialogResult = DialogResult.Cancel };
        Controls.AddRange([l1, name, l2, detail, byId, byShop, l3, id, kind, l4, pick, paste, text, summary, note, error, ok, cancel]);
        AcceptButton = ok;
        CancelButton = cancel;

        void Show()
        {
            bool s = byShop.Checked;
            foreach (var c in new Control[] { l3, id, kind }) c.Visible = !s;
            foreach (var c in new Control[] { l4, pick, paste, text, summary }) c.Visible = s;
            note.Text = s
                ? "QR ที่ลูกค้าสแกนเป็น QR ร้านค้าเดิมที่ใส่ยอดให้ เงินเข้าตามที่ธนาคารผูกไว้ และขึ้นในแอปร้านค้า ใส่เลขที่บิลลงไปไม่ได้ · หลังบันทึกให้กด \"ทดสอบสแกน QR 1 บาท\" ตรวจชื่อผู้รับ"
                : "เงินเข้าบัญชีที่ผูกกับพร้อมเพย์นี้ที่ธนาคาร ไม่ใช่เลขบัญชีที่พิมพ์ด้านบน · หลังบันทึกให้กด \"ทดสอบสแกน QR 1 บาท\" ตรวจชื่อบัญชีผู้รับ";
            AcceptButton = s && text.Focused ? null : ok;
        }
        void ShowKind()
        {
            kind.Text = PromptPay.TryNormalize(id.Text, out _, out PromptPayKind k, out _)
                ? k switch { PromptPayKind.Phone => "✓ เบอร์มือถือ", PromptPayKind.TaxId => "✓ เลข 13 หลัก", _ => "✓ e-Wallet" }
                : "";
        }
        void ShowSummary()
        {
            if (text.Text.Trim() == "") { summary.ForeColor = Color.DimGray; summary.Text = ""; return; }
            var q = ShopQr.Parse(text.Text, out var why);
            summary.ForeColor = q != null ? Green : Red;
            summary.Text = q != null ? "✓ " + q.Summary : "✗ " + why;
        }
        void FromImage(Image? img)
        {
            if (img == null) { error.Text = "✗ ไม่มีรูปในคลิปบอร์ด — คัดลอกรูป QR ก่อน"; return; }
            var t = QrReader.Read(img);
            if (t == null) { error.Text = "✗ หา QR ในรูปไม่เจอ — ลองครอปรูปให้เหลือแต่ QR หรือใช้รูปที่ชัดกว่านี้"; return; }
            error.Text = "";
            text.Text = t;
        }
        pick.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Title = "เลือกรูป QR ร้านค้า", Filter = "รูปภาพ|*.png;*.jpg;*.jpeg;*.bmp;*.gif|ทุกไฟล์|*.*" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try { using var img = Image.FromFile(d.FileName); FromImage(img); }
            catch (Exception e) { error.Text = "✗ เปิดรูปไม่ได้: " + e.Message; }
        };
        paste.Click += (_, _) =>
        {
            try
            {
                if (Clipboard.ContainsImage()) { using var img = Clipboard.GetImage(); FromImage(img); }
                else if (Clipboard.ContainsText() && ShopQr.Looks(Clipboard.GetText())) text.Text = Clipboard.GetText().Trim();
                else FromImage(null);
            }
            catch (Exception e) { error.Text = "✗ " + e.Message; }
        };
        byId.CheckedChanged += (_, _) => Show();
        text.GotFocus += (_, _) => Show();
        text.LostFocus += (_, _) => Show();
        id.TextChanged += (_, _) => ShowKind();
        text.TextChanged += (_, _) => ShowSummary();
        Show();
        ShowKind();
        ShowSummary();

        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK) return;
            if (name.Text.Trim() == "") { error.Text = "✗ ใส่ชื่อที่แสดง"; e.Cancel = true; return; }
            string stored, why;
            if (byShop.Checked && text.Text.Trim() == "") { stored = ""; why = "เลือกรูป QR ร้านค้า หรือวางข้อความ QR"; }
            else if (byShop.Checked && !ShopQr.Looks(text.Text)) { stored = ""; why = "ข้อความ QR ร้านค้าต้องขึ้นต้นด้วย 000201…"; }
            else if (!byShop.Checked && ShopQr.Looks(id.Text)) { stored = ""; why = "นี่คือข้อความ QR ร้านค้า — เลือก \"QR ร้านค้า\" ด้านบน"; }
            else Payee.TryNormalize(byShop.Checked ? text.Text : id.Text, out stored, out why);
            if (stored == "") { error.Text = "✗ " + why; e.Cancel = true; return; }
            Result = new Account { Name = name.Text.Trim(), Detail = detail.Text.Trim(), PromptPayId = stored };
        };
    }
}
