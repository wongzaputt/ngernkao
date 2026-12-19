using System.Globalization;
using System.Text.Json;

namespace NgernKao;

// The QRs made for each bill number, so a second QR for the same bill is
// pointed out before it is made: the customer may have paid already, or
// someone is making QRs they should not. NgernKaoServer keeps it in memory
// (built from its log at start); NgernKao keeps it in a file beside its
// sealed log, which cannot be read without the PIN. Kept for 62 days.
public sealed class RepeatIndex
{
    public sealed record Hit(DateTime At, decimal Amount, string Where);

    public const int KeepDays = 62;

    readonly object gate = new();
    Dictionary<string, List<Hit>> byDoc = [];

    public static string Key(string? doc) => (doc ?? "").Trim().ToUpperInvariant();

    public List<Hit> Of(string? doc)
    {
        var k = Key(doc);
        if (k == "") return [];
        lock (gate) return byDoc.TryGetValue(k, out var l) ? [.. l] : [];
    }

    // Adds a QR; returns which QR of the bill it is (1 = the first). No bill number: 0.
    public int Add(string? doc, DateTime at, decimal amount, string where)
    {
        var k = Key(doc);
        if (k == "") return 0;
        lock (gate)
        {
            if (!byDoc.TryGetValue(k, out var l)) byDoc[k] = l = [];
            l.Add(new(at, amount, where));
            return l.Count;
        }
    }

    public void Forget(DateTime before)
    {
        lock (gate)
        {
            foreach (var k in byDoc.Keys.ToList())
            {
                byDoc[k].RemoveAll(h => h.At < before);
                if (byDoc[k].Count == 0) byDoc.Remove(k);
            }
        }
    }

    // For the cashier, in two lines; "" when the bill has no QR yet.
    public static string Warning(string doc, IReadOnlyList<Hit> hits)
    {
        if (hits.Count == 0) return "";
        var last = hits[^1];
        var th = CultureInfo.InvariantCulture;
        return "⚠ บิล " + doc.Trim() + " สร้าง QR ไปแล้ว " + hits.Count + " ครั้ง — ล่าสุด " + last.At.ToString("d/M HH:mm", th) + " ยอด " + Money.Baht(last.Amount) +
               (last.Where != "" ? " (" + last.Where + ")" : "") + "\nตรวจในแอปธนาคารว่าลูกค้ายังไม่ได้โอน ก่อนสร้าง QR ใหม่";
    }

    // ---- a file (NgernKao) ----

    sealed record Row(string Doc, DateTime At, decimal Amount, string Where);

    public static RepeatIndex Load(string file)
    {
        var x = new RepeatIndex();
        try
        {
            if (File.Exists(file))
                foreach (var r in JsonSerializer.Deserialize<List<Row>>(File.ReadAllText(file)) ?? [])
                    x.Add(r.Doc, r.At, r.Amount, r.Where ?? "");
        }
        catch { } // a damaged file only loses the warnings
        x.Forget(DateTime.Now.AddDays(-KeepDays));
        return x;
    }

    public void Save(string file)
    {
        List<Row> rows;
        lock (gate) rows = byDoc.SelectMany(kv => kv.Value.Select(h => new Row(kv.Key, h.At, h.Amount, h.Where))).OrderBy(r => r.At).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(rows));
        File.Move(tmp, file, overwrite: true);
    }
}
