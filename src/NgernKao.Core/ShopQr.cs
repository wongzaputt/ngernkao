using System.Globalization;

namespace NgernKao;

// A shop QR (e.g. K Shop of KBank): a fixed Thai QR the bank gives the shop,
// mostly a bill payment (tag 30: the bank's Biller ID and the shop's Ref1 /
// Ref2) rather than a PromptPay ID. Its text is kept as a template and each
// sale gets the same QR with the amount in it: tag 54 holds the amount, the
// CRC is made again, every other field stays as it is. That is what the bank
// app itself makes when the shop types an amount, so the money goes the same
// way and shows in the shop's app. The bill number cannot go in: Ref1/Ref2
// belong to the bank's set-up of the shop.
public sealed record ShopQr(string Text, string Kind, string Biller, string Ref1, string Ref2, string Id)
{
    public const string AidPromptPay = "A000000677010111"; // tag 29
    public const string AidBill = "A000000677010112";      // tag 30

    public bool IsBill => Kind == "bill";

    public static bool Looks(string? s) => (s ?? "").Trim().StartsWith("000201", StringComparison.Ordinal);

    public static List<(string Tag, string Value)>? Fields(string s)
    {
        var list = new List<(string, string)>();
        for (int i = 0; i < s.Length;)
        {
            if (i + 4 > s.Length || !int.TryParse(s.AsSpan(i + 2, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var n) || i + 4 + n > s.Length) return null;
            list.Add((s.Substring(i, 2), s.Substring(i + 4, n)));
            i += 4 + n;
        }
        return list;
    }

    static string? Get(List<(string Tag, string Value)> f, string tag) => f.FirstOrDefault(x => x.Tag == tag).Value;

    // Checks the text read from the shop's QR; null and why when it will not do.
    public static ShopQr? Parse(string? text, out string why)
    {
        why = "";
        var s = (text ?? "").Trim();
        if (s.Length < 30 || s.Length > 512 || !Looks(s)) { why = "ข้อความ QR ร้านค้าต้องขึ้นต้นด้วย 000201…"; return null; }
        if (s.Any(c => c < 0x20 || c > 0x7e)) { why = "ข้อความ QR ร้านค้ามีตัวอักษรที่ไม่รองรับ"; return null; }
        var f = Fields(s);
        if (f == null || f.Count < 2) { why = "ข้อความ QR ไม่ครบหรือไม่ถูกต้อง"; return null; }
        var last = f[^1];
        if (last.Tag != "63" || last.Value.Length != 4) { why = "ข้อความ QR ไม่มีรหัสตรวจสอบ (CRC) ท้ายข้อความ"; return null; }
        if (!string.Equals(last.Value, PromptPay.Crc16(s[..^4]).ToString("X4"), StringComparison.OrdinalIgnoreCase))
        { why = "รหัสตรวจสอบ (CRC) ไม่ตรง — คัดลอกข้อความ QR มาไม่ครบหรือผิด"; return null; }
        if (Get(f, "53") != "764") { why = "QR นี้ไม่ใช่สกุลเงินบาท"; return null; }
        if (Get(f, "30") is string t30 && Fields(t30) is { } b && Get(b, "00") == AidBill)
        {
            var biller = Get(b, "01") ?? "";
            var ref1 = Get(b, "02") ?? "";
            if (biller == "" || ref1 == "") { why = "QR ชำระบิลไม่มี Biller ID หรือ Ref1"; return null; }
            return new(s, "bill", biller, ref1, Get(b, "03") ?? "", "");
        }
        if (Get(f, "29") is string t29 && Fields(t29) is { } p && Get(p, "00") == AidPromptPay)
        {
            var id = Get(p, "01") ?? Get(p, "02") ?? Get(p, "03") ?? "";
            if (id != "") return new(s, "promptpay", "", "", "", id);
        }
        why = "ไม่พบผู้รับเงิน (พร้อมเพย์ หรือ ชำระบิล) ใน QR นี้";
        return null;
    }

    // The shop's QR with the amount in it.
    public string Payload(decimal amount)
    {
        if (amount < 0 || amount > PromptPay.MaxAmount) throw new ArgumentOutOfRangeException(nameof(amount), "ยอดเงินไม่ถูกต้อง");
        if (amount == 0) return Text;
        var amt = Math.Round(amount, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);
        var sb = new System.Text.StringBuilder();
        void Put(string tag, string v) => sb.Append(tag).Append(v.Length.ToString("00", CultureInfo.InvariantCulture)).Append(v);
        bool placed = false;
        foreach (var (tag, v) in Fields(Text)!)
        {
            if (tag is "63" or "54") continue;
            if (!placed && string.CompareOrdinal(tag, "54") > 0) { Put("54", amt); placed = true; } // fields stay in tag order
            Put(tag, v);
        }
        if (!placed) Put("54", amt);
        var s = sb.Append("6304").ToString();
        return s + PromptPay.Crc16(s).ToString("X4");
    }

    // For the screens: no full reference numbers.
    public string Mask => IsBill
        ? "QR ร้านค้า ···" + Tail(Ref2 != "" ? Ref2 : Ref1) // Ref2 tells a shop's devices apart (K Shop)
        : "QR ร้านค้า ···" + Tail(Id);

    // For the owner, when it is added.
    public string Summary => IsBill
        ? "QR ร้านค้า (ชำระบิล) · Biller " + Biller + " · Ref1 " + Ref1 + (Ref2 != "" ? " · Ref2 " + Ref2 : "")
        : "QR ร้านค้า (พร้อมเพย์) · " + Id;

    static string Tail(string s) => s.Length <= 4 ? s : s[^4..];
}

// Where the money goes: a PromptPay ID or a shop QR's text, both kept in an
// account's PromptPayId (so files, signatures and the server's data stay as
// they were).
public static class Payee
{
    public static bool IsShopQr(string? stored) => ShopQr.Looks(stored);

    // What the owner typed or pasted, as it is to be kept; false and why.
    public static bool TryNormalize(string? input, out string stored, out string why)
    {
        stored = "";
        if (ShopQr.Looks(input))
        {
            var q = ShopQr.Parse(input, out why);
            if (q == null) return false;
            stored = q.Text;
            return true;
        }
        return PromptPay.TryNormalize(input, out stored, out PromptPayKind _, out why);
    }

    public static string Payload(string stored, decimal amount) =>
        IsShopQr(stored)
            ? (ShopQr.Parse(stored, out var why) ?? throw new FormatException(why)).Payload(amount)
            : PromptPay.Payload(stored, amount);

    // e.g. "พร้อมเพย์ 08x-xxx-5678" or "QR ร้านค้า ···1234".
    public static string Label(string stored) =>
        IsShopQr(stored) ? ShopQr.Parse(stored, out _)?.Mask ?? "QR ร้านค้า (ใช้ไม่ได้)" : "พร้อมเพย์ " + PromptPay.Mask(stored);

    // A label from the server: older servers send the masked PromptPay ID alone.
    public static string LabelOf(string mask) => mask.StartsWith("QR", StringComparison.Ordinal) ? mask : "พร้อมเพย์ " + mask;
}
