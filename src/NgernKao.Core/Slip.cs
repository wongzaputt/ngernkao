namespace NgernKao;

public enum SlipKind { Text, Pair, Rule, Qr, Space }

// One row of a printed slip. Text: Left, wrapped (Center = centred).
// Pair: Left wrapped on the left, Right on the right edge. Size in points.
public sealed record SlipRow(SlipKind Kind, string Left = "", string Right = "", float Size = 9, bool Bold = false, bool Center = false);

// What goes on the 80 mm (or 58 mm) slip: the bill's items when asked for
// (พิมพ์รายการ+QR), then the payment QR with the amount. Only the rows: the
// drawing is SlipPrinter's, so this part is checked without a printer.
public static class Slip
{
    public static List<SlipRow> Build(Account account, decimal amount, string note, ExpressData.Bill? bill, DateTime now, string footer = "", string fingerprint = "")
    {
        var rows = new List<SlipRow>();
        if (bill != null)
        {
            rows.Add(new(SlipKind.Text, account.Name, Size: 11, Bold: true, Center: true));
            rows.Add(new(SlipKind.Pair, "เลขที่ " + bill.DocNo, "วันที่ " + Money.ThaiDate(bill.Date ?? now)));
            rows.Add(new(SlipKind.Rule));
            for (int i = 0; i < bill.Lines.Count; i++)
            {
                var l = bill.Lines[i];
                rows.Add(new(SlipKind.Text, (i + 1) + ". " + l.Name));
                rows.Add(new(SlipKind.Pair, "    " + Money.Qty(l.Qty) + " " + l.Unit + " x " + Money.Baht(l.Price) + (l.Disc != "" ? " ลด " + l.Disc : ""), Money.Baht(l.Amount)));
            }
            rows.Add(new(SlipKind.Rule));
            if (bill.Discount != 0 || bill.Vat != 0) rows.Add(new(SlipKind.Pair, "รวมเป็นเงิน", Money.Baht(bill.Amount)));
            if (bill.Discount != 0) rows.Add(new(SlipKind.Pair, "ส่วนลด", Money.Baht(-bill.Discount)));
            if (bill.Vat != 0) rows.Add(new(SlipKind.Pair, "ภาษีมูลค่าเพิ่ม", Money.Baht(bill.Vat)));
            rows.Add(new(SlipKind.Pair, "ยอดรวม " + bill.Lines.Count + " รายการ", Money.Baht(bill.Net) + " บาท", 10, true));
            rows.Add(new(SlipKind.Rule));
            rows.Add(new(SlipKind.Space));
        }
        rows.Add(new(SlipKind.Text, account.Name, Size: 10, Bold: true, Center: true));
        rows.Add(new(SlipKind.Text, "สแกนจ่ายด้วย Thai QR Payment", Center: true));
        rows.Add(new(SlipKind.Text, "ใช้แอปธนาคารใดก็ได้", Center: true));
        rows.Add(new(SlipKind.Qr));
        rows.Add(new(SlipKind.Text, Money.Baht(amount) + " บาท", Size: 16, Bold: true, Center: true));
        if (account.Detail != "") rows.Add(new(SlipKind.Text, account.Detail, Center: true));
        if (note != "") rows.Add(new(SlipKind.Text, "อ้างอิง: " + note, Center: true));
        rows.Add(new(SlipKind.Text, Money.ThaiDate(now) + " " + now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), Size: 8, Center: true));
        rows.Add(new(SlipKind.Text, "กรุณาตรวจสอบชื่อบัญชีก่อนยืนยันการโอน", Size: 8, Center: true));
        if (fingerprint != "") rows.Add(new(SlipKind.Text, "รหัสชุดบัญชี " + fingerprint, Size: 8, Center: true));
        if (footer.Trim() != "") rows.Add(new(SlipKind.Text, footer.Trim(), Size: 8, Center: true));
        return rows;
    }
}
