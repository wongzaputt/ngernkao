namespace NgernKao;

// The items of a cash-sale bill, read from Express's own data files (the DBF
// tables of a company folder such as C:\EXPRESS\DATA\COMPANY69), for the
// customer screen. Read only. Express writes the lines as soon as the cashier
// saves the bill or presses ESC. The items are shown only when they add up to
// the bill header and the header matches the total on the screen; otherwise
// the customer screen shows the QR alone. The QR amount never comes from here.
public static class ExpressData
{
    public sealed record Line(string Name, decimal Qty, string Unit, decimal Price, string Disc, decimal Amount);

    // Amount = sum of the lines, Discount = bill discount, Vat = VAT added on
    // top (0 when included in the prices), Net = total due. Date: the bill's
    // date when Express has one (for the printed slip).
    public sealed record Bill(string DocNo, List<Line> Lines, decimal Amount, decimal Discount, decimal Vat, decimal Net, string Folder, DateTime? Date = null);

    // Only the newest records are read: a bill on the screen is a recent one.
    const int HeaderTail = 4000, LineTail = 8000;
    static string lastFolder = "";
    static readonly Dictionary<string, Dictionary<string, string>> unitCache = new(StringComparer.OrdinalIgnoreCase);

    // root: a company folder (holds STCRD.DBF), or the folder above several
    // company folders, where the one holding this bill is looked up (recently
    // written first). screenTotal null = no check against the screen (--preview).
    public static (Bill? Bill, string Why) Read(string root, string docNo, decimal? screenTotal)
    {
        root = (root ?? "").Trim();
        if (root == "") return (null, "ยังไม่ได้ตั้งโฟลเดอร์ข้อมูล Express");
        if (docNo == "") return (null, "ไม่มีเลขที่บิล");
        try
        {
            if (!Directory.Exists(root)) return (null, "เปิดโฟลเดอร์ข้อมูล Express ไม่ได้ (" + root + ")");
            string why = "ไม่พบบิล " + docNo + " ในข้อมูล Express (" + root + ")";
            foreach (var dir in Folders(root))
            {
                var r = ReadIn(dir, docNo, screenTotal);
                if (r.Bill != null) { lastFolder = dir; return r; }
                if (r.Why != "") why = r.Why;
            }
            return (null, why);
        }
        catch (Exception e)
        {
            return (null, "อ่านข้อมูล Express ไม่ได้: " + e.Message);
        }
    }

    // Is this a company folder, or a folder above company folders?
    public static bool LooksLikeData(string root)
    {
        try
        {
            root = (root ?? "").Trim();
            if (root == "" || !Directory.Exists(root)) return false;
            if (File.Exists(Path.Combine(root, "STCRD.DBF"))) return true;
            return Directory.GetDirectories(root).Any(d => File.Exists(Path.Combine(d, "STCRD.DBF")));
        }
        catch { return false; }
    }

    static IEnumerable<string> Folders(string root)
    {
        if (File.Exists(Path.Combine(root, "STCRD.DBF"))) { yield return root; yield break; }
        if (lastFolder != "" && string.Equals(Path.GetDirectoryName(lastFolder)?.TrimEnd('\\', '/'), root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            yield return lastFolder;
        var cut = DateTime.Now.AddDays(-14);
        var dirs = Directory.GetDirectories(root)
            .Select(d => (d, f: new FileInfo(Path.Combine(d, "STCRD.DBF"))))
            .Where(x => x.f.Exists && x.f.LastWriteTime > cut && x.d != lastFolder)
            .OrderByDescending(x => x.f.LastWriteTime);
        foreach (var x in dirs) yield return x.d;
    }

    // Why = "" when the bill is not in this folder at all.
    static (Bill? Bill, string Why) ReadIn(string dir, string docNo, decimal? screenTotal)
    {
        Dbf.Rec? head = null;
        using (var ar = new Dbf(Path.Combine(dir, "ARTRN.DBF")))
            foreach (var r in ar.Tail(HeaderTail))
                if (!r.Deleted && r.S("DOCNUM") == docNo) head = r;
        if (head is not { } h) return (null, "");
        var folder = Path.GetFileName(dir.TrimEnd('\\', '/'));
        decimal amount = h.B("AMOUNT"), disc = h.B("DISCAMT"), aft = h.B("AFTDISC"), vat = h.B("VATAMT"), net = h.B("NETAMT");
        if (screenTotal is { } st && net != st)
            return (null, "ยอดในข้อมูล Express (" + folder + ") " + Money.Baht(net) + " ไม่ตรงกับหน้าจอ " + Money.Baht(st));

        var units = Units(dir);
        var lines = new List<(int Seq, Line L)>();
        using (var crd = new Dbf(Path.Combine(dir, "STCRD.DBF")))
            foreach (var r in crd.Tail(LineTail))
            {
                if (r.Deleted || r.S("DOCNUM") != docNo) continue;
                var code = r.S("TQUCOD");
                lines.Add((int.TryParse(r.S("SEQNUM"), out var s) ? s : 999,
                    new Line(r.S("STKDES"), r.B("TRNQTY", 4), units.GetValueOrDefault(code, code), r.B("UNITPR", 4), r.S("DISC"), r.B("TRNVAL"))));
            }
        if (lines.Count == 0) return (null, "ไม่พบรายการสินค้าของบิล " + docNo + " (" + folder + ")");
        var sum = lines.Sum(x => x.L.Amount);
        if (sum != amount)
            return (null, "ผลรวมรายการ " + Money.Baht(sum) + " ไม่ตรงกับหัวบิล " + Money.Baht(amount));
        // VAT is shown only when it is added on top of the prices.
        decimal added = net - aft;
        if (added != 0 && added != vat)
            return (null, "ยอดรวมของบิลในข้อมูล Express คำนวณไม่ตรง");
        DateTime? date = null;
        if (h.Has("DOCDAT") && DateTime.TryParseExact(h.S("DOCDAT"), "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dd))
            date = dd;
        return (new Bill(docNo, lines.OrderBy(x => x.Seq).Select(x => x.L).ToList(), amount, disc, added, net, folder, date), "");
    }

    // Unit codes to names, from ISTAB.DBF table 20.
    static Dictionary<string, string> Units(string dir)
    {
        lock (unitCache)
        {
            if (unitCache.TryGetValue(dir, out var u)) return u;
            u = [];
            try
            {
                using var t = new Dbf(Path.Combine(dir, "ISTAB.DBF"));
                foreach (var r in t.Tail(int.MaxValue))
                    if (!r.Deleted && r.S("TABTYP") == "20")
                    {
                        var name = r.S("TYPDES");
                        u[r.S("TYPCOD")] = name != "" ? name : r.S("SHORTNAM");
                    }
            }
            catch { } // unit codes are shown as they are
            unitCache[dir] = u;
            return u;
        }
    }

    // A made-up bill for --preview: not anyone's real products.
    public static Bill Sample() => new("1S6900000",
    [
        new("สินค้าตัวอย่าง A (12x1ลิตร)", 12, "ขวด", 100, "", 1200),
        new("สินค้าตัวอย่าง A (12x1ลิตร) แถม", 1, "ขวด", 0, "", 0),
        new("สินค้าตัวอย่าง B (6x4ลิตร)", 6, "แกลลอน", 350, "", 2100),
        new("สินค้าตัวอย่าง C (1 กก.)", 3, "ถุง", 185, "5%", 527.25m),
    ], 3827.25m, 27.25m, 0, 3800, "ตัวอย่าง");
}
