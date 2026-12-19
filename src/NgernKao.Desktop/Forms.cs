using static NgernKao.Ui;

namespace NgernKao;

// Step 1: the amount read from Express, large, for the cashier to check, and
// the account to receive it (the default account chosen first).
// Enter = make the QR, Esc = cancel, 1–9 = pick an account.
public sealed class ConfirmForm : Form
{
    readonly List<RadioButton> radios = [];
    readonly List<Account> accounts;

    public Account Selected => accounts[Math.Max(0, radios.FindIndex(r => r.Checked))];

    // repeat: this bill has had a QR before (RepeatIndex.Warning), in red.
    public ConfirmForm(ExpressRead read, List<Account> accounts, int defaultAccount, string warning = "", string fingerprint = "", string repeat = "")
    {
        this.accounts = accounts;
        Text = AppInfo.Title + " — ยืนยันยอด";
        TopMost = true;
        Place(this);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        KeyPreview = true;
        BackColor = Color.White;
        int w = S(680), rowH = S(62);

        var head = new Label { Text = read.Describe, Font = F(14, read.Kind == "bill" ? FontStyle.Bold : FontStyle.Regular), AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(S(20), S(8), w - S(40), S(56)) };
        var amt = new Label { Text = Money.Baht(read.Amount) + " บาท", Font = F(44, FontStyle.Bold), ForeColor = Teal, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, S(64), w, S(100)) };
        var pick = new Label { Text = "รับโอนเข้าบัญชี (คลิกเลือก หรือกดเลข 1–" + Math.Min(9, accounts.Count) + ")" + (fingerprint != "" ? " · รหัสชุดบัญชี " + fingerprint : ""), Font = F(13, FontStyle.Bold), AutoSize = false, Bounds = new Rectangle(S(40), S(172), w - S(80), S(30)) };
        Controls.AddRange([head, amt, pick]);

        // On a short screen (1366×768) many accounts scroll inside the box
        // instead of pushing the buttons off the screen.
        int fixedH = S(206 + 16 + (read.Kind == "bill" ? 30 : 0) + (warning != "" ? 30 : 0) + (repeat != "" ? 56 : 0) + 46 + 56 + 24);
        int room = WorkArea.Height - S(16) - SizeFromClientSize(Size.Empty).Height - fixedH;
        int full = rowH * accounts.Count + S(8);
        var box = new Panel { Bounds = new Rectangle(S(40), S(206), w - S(80), Math.Min(full, Math.Max(rowH * 2 + S(8), room))), BorderStyle = BorderStyle.FixedSingle };
        box.AutoScroll = box.Height < full;
        int def = defaultAccount >= 0 && defaultAccount < accounts.Count ? defaultAccount : 0;
        for (int i = 0; i < accounts.Count; i++)
        {
            var a = accounts[i];
            var r = new RadioButton
            {
                Text = (i < 9 ? (i + 1) + ". " : "") + a.Name + "\nพร้อมเพย์ " + a.Masked + (a.Detail != "" ? " · " + a.Detail : ""),
                Font = F(12),
                AutoSize = false,
                Bounds = new Rectangle(S(10), S(4) + i * rowH, box.Width - S(24) - (box.AutoScroll ? SystemInformation.VerticalScrollBarWidth : 0), rowH - S(4)),
                Checked = i == def,
                TabStop = true,
            };
            r.CheckedChanged += (_, _) => Mark(r);
            Mark(r);
            radios.Add(r);
            box.Controls.Add(r);
        }
        Controls.Add(box);

        int y = box.Bottom + S(16);
        // A billing note shows the amount owed as of its last F8 → ESC.
        if (read.Kind == "bill")
        {
            var note = new Label { Text = "ยอดตามหน้าจอ Express — ถ้ารับชำระหลังวางบิล ให้กด F8 แล้ว ESC ให้ยอดค้างอัปเดตก่อน", Font = F(11), ForeColor = Color.FromArgb(180, 83, 9), AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(S(20), y, w - S(40), S(26)) };
            Controls.Add(note);
            y += S(30);
        }
        if (warning != "")
        {
            Controls.Add(new Label { Text = "⚠ " + warning, Font = F(11, FontStyle.Bold), ForeColor = Color.FromArgb(180, 83, 9), AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(S(20), y, w - S(40), S(26)) });
            y += S(30);
        }
        if (repeat != "")
        {
            Controls.Add(new Label { Text = repeat, Font = F(11, FontStyle.Bold), ForeColor = Red, BackColor = Color.FromArgb(254, 242, 242), AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(S(20), y, w - S(40), S(52)) });
            y += S(56);
        }
        var ask = new Label { Text = "ยอดและบัญชีถูกต้อง? กด Enter เพื่อสร้าง QR · Esc = ยกเลิก", Font = F(13, FontStyle.Bold), AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, y, w, S(34)) };
        var ok = new Button { Text = "✓ สร้าง QR (Enter)", Font = F(14, FontStyle.Bold), Bounds = new Rectangle(w / 2 - S(240), y + S(46), S(250), S(56)), DialogResult = DialogResult.OK, BackColor = Color.FromArgb(22, 163, 74), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        var cancel = new Button { Text = "ยกเลิก (Esc)", Font = F(14), Bounds = new Rectangle(w / 2 + S(30), y + S(46), S(200), S(56)), DialogResult = DialogResult.Cancel };
        Controls.AddRange([ask, ok, cancel]);
        ClientSize = new Size(w, y + S(46) + S(56) + S(24));
        AcceptButton = ok;
        CancelButton = cancel;
        // Focus the button first: a radio button that takes the focus when the
        // window opens checks itself and would change the account chosen.
        ok.TabIndex = 0;
        cancel.TabIndex = 1;
        box.TabIndex = 2;
        ActiveControl = ok;
        KeyDown += (_, e) =>
        {
            int n = e.KeyCode is >= Keys.D1 and <= Keys.D9 ? e.KeyCode - Keys.D1 : e.KeyCode is >= Keys.NumPad1 and <= Keys.NumPad9 ? e.KeyCode - Keys.NumPad1 : -1;
            if (n >= 0 && n < radios.Count) { radios[n].Checked = true; box.ScrollControlIntoView(radios[n]); e.Handled = true; }
        };
        Shown += (_, _) => { if (radios.Count > 0) box.ScrollControlIntoView(radios[def]); Activate(); ok.Focus(); };
    }

    static void Mark(RadioButton r)
    {
        r.BackColor = r.Checked ? Color.FromArgb(220, 252, 231) : Color.White;
        r.Font = F(12, r.Checked ? FontStyle.Bold : FontStyle.Regular);
    }
}

// Step 2: the QR for the customer to scan from the cashier's screen. With a
// customer screen (จอเสริม) the QR also goes full screen there; closing this
// window closes it too. With a slip printer: พิมพ์รายการ+QR (W) and พิมพ์ QR (P),
// never automatically; the window closes after printing. Esc closes.
public sealed class QrForm : Form
{
    readonly Label status;
    readonly Button? printBtn, billBtn;
    readonly string? payload;
    readonly string note, printer, footer, fingerprint;
    readonly Account account;
    readonly decimal amount;
    readonly int paper;
    readonly ExpressData.Bill? printBill;

    // bill: the items for the customer screen (null = QR only); itemsWhy: why
    // they are not shown. printBill: the items for พิมพ์รายการ+QR; printWhy:
    // why there are none. cfg: the printer (null = no print buttons, e.g. the test QR).
    // payload null: a PC set to "scan on the tablet only" — no QR here, on
    // the extra screen or on paper; the customer scans the tablet.
    public QrForm(string? payload, Account account, decimal amount, string note = "", Screen? customer = null,
                  ExpressData.Bill? bill = null, string itemsWhy = "", bool test = false,
                  LocalSettings? cfg = null, ExpressData.Bill? printBill = null, string printWhy = "", string tablet = "",
                  string fingerprint = "")
    {
        this.fingerprint = fingerprint;
        if (payload == null) { customer = null; cfg = null; }
        this.payload = payload;
        this.account = account;
        this.amount = amount;
        this.note = note;
        this.printBill = printBill;
        printer = cfg?.PrinterName ?? "";
        paper = cfg?.PaperWidth ?? 80;
        footer = cfg?.SlipFooter ?? "";
        Text = AppInfo.Title + (test ? " — ทดสอบ QR" : " — สแกนจ่าย " + Money.Baht(amount) + " บาท");
        TopMost = true;
        Place(this);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        BackColor = Color.White;
        KeyPreview = true;

        // The whole window fits the screen: on 1366×768 the QR gets smaller
        // instead of the buttons going under the taskbar.
        int room = WorkArea.Height - S(16) - SizeFromClientSize(Size.Empty).Height - S(340);
        int qrSize = customer != null ? S(220) : Math.Clamp(room, S(200), S(560));
        ClientSize = new Size(Math.Max(qrSize + S(80), S(680)), qrSize + S(340));
        int w = ClientSize.Width;

        var title = new Label { Text = (test ? "ทดสอบ: " : "") + account.Name, Font = F(18, FontStyle.Bold), AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(S(10), S(10), w - S(20), S(40)) };
        var acc = new Label { Text = (account.Detail != "" ? account.Detail : "พร้อมเพย์ " + account.Masked) + (fingerprint != "" ? " · รหัสชุดบัญชี " + fingerprint : ""), Font = F(12), ForeColor = Color.DimGray, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(S(10), S(50), w - S(20), S(26)) };
        Control pic = payload != null
            ? new PictureBox { Image = QrBitmap(payload, qrSize), SizeMode = PictureBoxSizeMode.Zoom, Bounds = new Rectangle((w - qrSize) / 2, S(80), qrSize, qrSize) }
            : new Label { Text = "📱\nให้ลูกค้าสแกน QR\nที่แท็บเล็ต", Font = F(26, FontStyle.Bold), ForeColor = Teal, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(S(20), S(80), w - S(40), qrSize) };
        var amt = new Label { Text = Money.Baht(amount) + " บาท", Font = F(36, FontStyle.Bold), ForeColor = Teal, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, S(84) + qrSize, w, S(70)) };
        var hint = new Label { Text = (note != "" ? note + " · " : "") + (payload != null ? "สแกนด้วยแอปธนาคาร ยอดเงินขึ้นให้อัตโนมัติ" : "เครื่องนี้ตั้งให้สแกนจากแท็บเล็ตเท่านั้น"), Font = F(13), AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, S(154) + qrSize, w, S(30)) };
        var lines = new List<string>();
        if (test) lines.Add("สแกนด้วยแอปธนาคาร แล้วตรวจชื่อบัญชีผู้รับก่อนกดยืนยัน — เป็นการทดสอบ ไม่ต้องโอนจริง");
        else
        {
            if (customer != null) lines.Add("QR แสดงบนจอเสริมแล้ว" + (bill != null ? " พร้อมรายการสินค้า " + bill.Lines.Count + " รายการ" : ""));
            if (tablet != "") lines.Add(tablet);
            if (itemsWhy != "") lines.Add("ไม่แสดงรายการสินค้า: " + itemsWhy);
            if (printer != "" && printBill == null && printWhy != "" && printWhy != itemsWhy) lines.Add("พิมพ์รายการไม่ได้: " + printWhy);
            lines.Add("ตรวจว่าเงินเข้าจริงในแอปธนาคารของร้านทุกครั้ง");
        }
        status = new Label
        {
            Text = string.Join("\n", lines),
            Font = F(11),
            ForeColor = test ? Color.FromArgb(180, 83, 9) : Color.Black,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleCenter,
            Bounds = new Rectangle(S(10), S(186) + qrSize, w - S(20), S(86)),
        };
        int by = S(276) + qrSize;
        var close = new Button { Text = "ปิด (Esc)", Font = F(13), DialogResult = DialogResult.Cancel };
        Controls.AddRange([title, acc, pic, amt, hint, status]);
        if (printer != "" && !test)
        {
            // พิมพ์รายการ+QR (W) · พิมพ์ QR (P) · ปิด (Esc)
            int bw = S(204), gap = S(12), x0 = (w - 3 * bw - 2 * gap) / 2;
            billBtn = new Button { Text = "🧾 พิมพ์รายการ+QR (W)", Font = F(12), Bounds = new Rectangle(x0, by, bw, S(52)), Enabled = printBill != null };
            printBtn = new Button { Text = "🖨 พิมพ์ QR (P)", Font = F(13), Bounds = new Rectangle(x0 + bw + gap, by, bw, S(52)) };
            close.Bounds = new Rectangle(x0 + 2 * (bw + gap), by, bw, S(52));
            Controls.AddRange([billBtn, printBtn]);
            printBtn.Click += async (_, _) => await Print(false);
            billBtn.Click += async (_, _) => await Print(true);
            KeyDown += async (_, e) =>
            {
                if (e.KeyCode == Keys.P && printBtn.Enabled) { e.Handled = true; await Print(false); }
                else if (e.KeyCode == Keys.W && billBtn.Enabled) { e.Handled = true; await Print(true); }
            };
        }
        else close.Bounds = new Rectangle((w - S(200)) / 2, by, S(200), S(52));
        Controls.Add(close);
        CancelButton = close;

        CustomerView? view = null;
        Shown += (_, _) =>
        {
            if (customer != null && payload != null)
            {
                var (above, below) = CustomerView.Texts(account.Name, account.Detail, amount, note, bill != null);
                view = new CustomerView(customer, payload, above, below, bill);
                view.Show(this);
            }
            Activate();
            close.Focus();
        };
        FormClosed += (_, _) => { view?.Close(); view?.Dispose(); (pic as PictureBox)?.Image?.Dispose(); };
    }

    // Tablet news that arrives after the window opened.
    public void SetTablet(string line)
    {
        if (IsDisposed || line == "") return;
        status.Text = line + "\n" + status.Text;
    }

    async Task Print(bool withBill)
    {
        if (printBtn == null || billBtn == null || payload == null) return;
        bool billOn = billBtn.Enabled;
        printBtn.Enabled = billBtn.Enabled = false;
        var before = status.Text;
        status.ForeColor = Color.Black;
        status.Text = "กำลังพิมพ์...";
        try
        {
            var rows = Slip.Build(account, amount, note, withBill ? printBill : null, DateTime.Now, footer, fingerprint);
            await Task.Run(() => SlipPrinter.Print(printer, paper, rows, payload));
            Log.Write("printed " + (withBill ? "bill+QR" : "QR") + " " + note);
            status.ForeColor = Green;
            status.Text = withBill ? "✓ พิมพ์รายการ+QR แล้ว" : "✓ พิมพ์ QR แล้ว";
            await Task.Delay(1200);
            Close();
            return;
        }
        catch (Exception e)
        {
            Log.Write("print failed: " + e.Message);
            status.ForeColor = Red;
            status.Text = "พิมพ์ไม่สำเร็จ: " + e.Message.Replace("\n", " ") + " — ให้ลูกค้าสแกนจากหน้าจอ\n" + before;
        }
        printBtn.Enabled = true;
        billBtn.Enabled = billOn;
    }
}
