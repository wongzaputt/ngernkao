using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static NgernKao.Ui;

namespace NgernKao;

// The sealed log of QRs and changes, opened with the PIN: by day, with the
// total per account (to check against the money in the bank app), the
// chain's problems (a line taken out or changed), and a CSV copy.
sealed class LogForm : Form
{
    sealed record Row(long Seq, string At, string Type, string User, string Doc, decimal? Amount, string Account, string Detail);

    readonly List<Row> all = [];
    readonly List<string> problems;

    // Asks for the PIN; the key, or null after a wrong PIN, a wait, or cancel.
    public static RSA? AskPin(string why = "ใส่ PIN 6 หลักของเจ้าของ เพื่อเปิดบันทึก QR")
    {
        var wait = Vault.Wait();
        if (wait > TimeSpan.Zero) { Ui.Message("ใส่ PIN ผิดหลายครั้ง รออีก " + Math.Ceiling(wait.TotalMinutes) + " นาที"); return null; }
        using var d = new PinDialog("PIN", why);
        if (d.ShowDialog() != DialogResult.OK) return null;
        var key = Vault.Unlock(d.Value);
        if (key == null)
        {
            var w = Vault.Wait();
            Ui.Message("PIN ไม่ถูกต้อง" + (w > TimeSpan.Zero ? " — ใส่ผิดหลายครั้ง รออีก " + Math.Ceiling(w.TotalMinutes) + " นาที" : ""));
        }
        return key;
    }

    readonly RSA key;
    string loaded = "";

    // The months from..to only: each entry is opened with the PIN's key, which takes a while for a long log.
    void LoadMonths(DateTime from, DateTime to)
    {
        string fm = ChainLog.Month(from), tm = ChainLog.Month(to);
        if (string.CompareOrdinal(fm, tm) > 0) (fm, tm) = (tm, fm);
        if (loaded == fm + tm) return;
        loaded = fm + tm;
        all.Clear();
        problems.Clear();
        var r = ChainLog.ReadMonths(Vault.LogFile, key, fm, tm);
        problems.AddRange(r.Problems);
        foreach (var e in r.Entries)
        {
            if (e.Data is not JsonObject d) { all.Add(new(e.Seq, "", "(เปิดไม่ได้)", "", "", null, "", "")); continue; }
            string S(string k) => d[k]?.ToString() ?? "";
            var type = S("type");
            decimal? amount = type == "qr" && d["amount"] is JsonNode a ? a.GetValue<decimal>() : null;
            var detail = type switch
            {
                "qr" => S("mask") + (d["repeat"] is JsonNode n && n.GetValue<int>() > 1 ? " · ⚠ QR ซ้ำบิลเดิม ครั้งที่ " + n.GetValue<int>() : ""),
                "accounts-changed" => "เดิม: " + Names(d["before"]) + " → ใหม่: " + Names(d["after"]),
                "locked" => Names(d["accounts"]),
                _ => "",
            };
            all.Add(new(e.Seq, S("at"), TypeName(type), S("user") + (S("machine") != "" ? "@" + S("machine") : ""), S("doc"), amount, S("account"), detail));
        }
    }

    public LogForm(RSA key)
    {
        this.key = key;
        problems = [];
        LoadMonths(DateTime.Today, DateTime.Today);

        Text = AppInfo.Title + " — บันทึก QR";
        Place(this);
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        Font = F(10);
        ClientSize = new Size(Math.Min(S(1000), WorkArea.Width - S(40)), Math.Min(S(640), WorkArea.Height - S(60)));

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = S(44), Padding = new Padding(S(8), S(8), S(8), 0), WrapContents = false };
        var from = new ThaiDateBox(DateTime.Today);
        var to = new ThaiDateBox(DateTime.Today);
        var qrOnly = new CheckBox { Text = "เฉพาะ QR", Checked = true, AutoSize = true, Margin = new Padding(S(12), S(4), 0, 0) };
        var csv = new Button { Text = "บันทึกเป็น CSV...", AutoSize = true };
        top.Controls.AddRange([new Label { Text = "ตั้งแต่", AutoSize = true, Margin = new Padding(0, S(6), S(4), 0) }, from,
                               new Label { Text = "ถึง", AutoSize = true, Margin = new Padding(S(8), S(6), S(4), 0) }, to, qrOnly, csv]);
        var state = new Label { Dock = DockStyle.Top, Height = S(52), Padding = new Padding(S(10), S(4), S(10), 0) };
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = Color.White,
        };
        foreach (var (h, wgt) in new[] { ("#", 6), ("เวลา", 18), ("ประเภท", 14), ("ผู้ใช้", 16), ("เลขที่บิล", 14), ("ยอด", 12), ("บัญชี", 18), ("รายละเอียด", 30) })
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = h, FillWeight = wgt });
        grid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        Controls.AddRange([grid, state, top]);

        List<Row> Shown()
        {
            var (a, b) = from.Value <= to.Value ? (from.Value, to.Value) : (to.Value, from.Value);
            string f = a.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), t = b.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " 99";
            return all.Where(x => (x.At == "" || (string.CompareOrdinal(x.At, f) >= 0 && string.CompareOrdinal(x.At, t) <= 0)) && (!qrOnly.Checked || x.Type == "QR")).ToList();
        }
        void Fill()
        {
            Cursor = Cursors.WaitCursor;
            try { LoadMonths(from.Value, to.Value); } finally { Cursor = Cursors.Default; }
            var rows = Shown();
            grid.Rows.Clear();
            // The latest on top; times in พ.ศ.
            foreach (var x in Enumerable.Reverse(rows)) grid.Rows.Add(x.Seq, ThaiDates.Stamp(x.At), x.Type, x.User, x.Doc, x.Amount is { } a ? Money.Baht(a) : "", x.Account, x.Detail);
            var qrs = rows.Where(x => x.Type == "QR").ToList();
            var by = string.Join(" · ", qrs.GroupBy(x => x.Account).Select(g => g.Key + " " + g.Count() + " ใบ " + Money.Baht(g.Sum(x => x.Amount ?? 0)) + " บาท"));
            state.ForeColor = problems.Count > 0 ? Red : Color.Black;
            state.Text = (problems.Count > 0 ? "⚠ บันทึกถูกแก้ไขหรือหายบางส่วน: " + string.Join(" · ", problems) : "✓ บันทึกต่อกันครบ ไม่มีการแก้ไข (" + all.Count + " รายการในเดือนที่เลือก)") +
                         "\nQR " + qrs.Count + " ใบ รวม " + Money.Baht(qrs.Sum(x => x.Amount ?? 0)) + " บาท" + (by != "" ? " — " + by : "") + " · เทียบกับเงินเข้าในแอปธนาคาร";
        }
        from.ValueChanged += (_, _) => Fill();
        to.ValueChanged += (_, _) => Fill();
        qrOnly.CheckedChanged += (_, _) => Fill();
        csv.Click += (_, _) =>
        {
            using var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "ngernkao-" + from.Value.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".csv" };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            string Q(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
            var sb = new StringBuilder("\uFEFFลำดับ,เวลา,ประเภท,ผู้ใช้,เลขที่บิล,ยอด,บัญชี,รายละเอียด\r\n");
            foreach (var x in Shown())
                sb.Append(string.Join(",", x.Seq, Q(x.At), Q(x.Type), Q(x.User), Q(x.Doc), x.Amount?.ToString("0.00", CultureInfo.InvariantCulture) ?? "", Q(x.Account), Q(x.Detail))).Append("\r\n");
            File.WriteAllText(d.FileName, sb.ToString(), Encoding.UTF8);
        };
        Fill();
    }

    static string Names(JsonNode? list) =>
        list is JsonArray a ? string.Join(", ", a.Select(x => x?["Name"]?.ToString() + " " + x?["mask"]?.ToString())) : "";

    static string TypeName(string t) => t switch
    {
        "qr" => "QR",
        "locked" => "ตั้ง PIN",
        "accounts-changed" => "แก้บัญชี",
        "pin-changed" => "เปลี่ยน PIN",
        "pin-wrong" => "PIN ผิด",
        "pin-reset" => "ตั้ง PIN ใหม่ด้วยรหัสกู้คืน",
        _ => t,
    };
}
