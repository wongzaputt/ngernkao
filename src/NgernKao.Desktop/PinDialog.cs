using static NgernKao.Ui;

namespace NgernKao;

// Asks for a 6-digit PIN (twice when setting one), or for the recovery code.
public sealed class PinDialog : Form
{
    readonly TextBox box, box2;

    public string Value => box.Text.Trim();

    public PinDialog(string title, string message, bool confirm = false, bool recoveryCode = false)
    {
        Text = AppInfo.Title + " — " + title;
        Place(this);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        Font = F(11);
        int w = S(440), L = S(20);
        var msg = new Label { Text = message, Bounds = new Rectangle(L, S(14), w - S(40), S(64)) };
        box = new TextBox
        {
            Font = F(recoveryCode ? 16 : 22), TextAlign = HorizontalAlignment.Center, MaxLength = recoveryCode ? 40 : 6,
            UseSystemPasswordChar = !recoveryCode, Bounds = new Rectangle(L, S(82), w - S(40), S(44)),
            PlaceholderText = recoveryCode ? "XXXXX-XXXXX-XXXXX-XXXXX" : "",
        };
        box2 = new TextBox
        {
            Font = F(22), TextAlign = HorizontalAlignment.Center, MaxLength = 6, UseSystemPasswordChar = true,
            Bounds = new Rectangle(L, S(134), w - S(40), S(44)), Visible = confirm, PlaceholderText = "ใส่อีกครั้ง",
        };
        int y = confirm ? S(186) : S(134);
        var error = new Label { ForeColor = Red, Bounds = new Rectangle(L, y, w - S(40), S(26)) };
        var ok = new Button { Text = "ตกลง", Bounds = new Rectangle(w - S(300), y + S(32), S(130), S(42)), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "ยกเลิก", Bounds = new Rectangle(w - S(150), y + S(32), S(130), S(42)), DialogResult = DialogResult.Cancel };
        Controls.AddRange([msg, box, box2, error, ok, cancel]);
        ClientSize = new Size(w, y + S(92));
        AcceptButton = ok;
        CancelButton = cancel;
        Shown += (_, _) => { Activate(); box.Focus(); };
        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK) return;
            if (recoveryCode)
            {
                if (box.Text.Count(char.IsLetterOrDigit) != 20) { error.Text = "รหัสกู้คืนมี 20 ตัว (ไม่นับขีด)"; e.Cancel = true; }
                return;
            }
            if (!PinLock.ValidPin(Value)) { error.Text = "PIN ต้องเป็นตัวเลข 6 หลัก"; e.Cancel = true; box.SelectAll(); return; }
            if (confirm && box2.Text.Trim() != Value) { error.Text = "PIN สองช่องไม่ตรงกัน"; e.Cancel = true; box2.SelectAll(); box2.Focus(); }
        };
    }
}

// Shows the recovery code once; the window closes only after the owner says
// it is written down.
public sealed class RecoveryCodeForm : Form
{
    public RecoveryCodeForm(string code)
    {
        Text = AppInfo.Title + " — รหัสกู้คืน";
        Place(this);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ControlBox = false;
        TopMost = true;
        Font = F(11);
        int w = S(560), L = S(20);
        var head = new Label { Text = "จดรหัสกู้คืนนี้เก็บไว้ในที่ปลอดภัย (ไม่ใช่ที่เครื่องนี้)", Font = F(13, FontStyle.Bold), Bounds = new Rectangle(L, S(14), w - S(40), S(30)) };
        var c = new TextBox { Text = code, ReadOnly = true, Font = new Font("Consolas", 20 * Ui.Scale, FontStyle.Bold, GraphicsUnit.Point), TextAlign = HorizontalAlignment.Center, Bounds = new Rectangle(L, S(52), w - S(40), S(44)) };
        var note = new Label
        {
            Text = "ถ้าลืม PIN ใช้รหัสนี้ตั้ง PIN ใหม่ได้ โดยบัญชีและบันทึกเดิมยังอยู่\nถ้าลืมทั้ง PIN และรหัสนี้ ต้องล้างแล้วตั้งบัญชีใหม่ และบันทึก QR เดิมจะเปิดอ่านไม่ได้อีก\nรหัสนี้จะไม่แสดงอีก",
            ForeColor = Color.FromArgb(180, 83, 9), Bounds = new Rectangle(L, S(104), w - S(40), S(74)),
        };
        var done = new CheckBox { Text = "จดรหัสกู้คืนไว้แล้ว", Bounds = new Rectangle(L, S(184), S(300), S(30)) };
        var ok = new Button { Text = "เสร็จ", Enabled = false, Bounds = new Rectangle(w - S(150), S(180), S(130), S(42)), DialogResult = DialogResult.OK };
        done.CheckedChanged += (_, _) => ok.Enabled = done.Checked;
        Controls.AddRange([head, c, note, done, ok]);
        ClientSize = new Size(w, S(236));
        AcceptButton = ok;
    }
}
