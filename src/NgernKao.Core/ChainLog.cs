using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NgernKao;

// An append-only log, one JSON line per entry, in one file a month
// (<name>-2026-12.jsonl beside <name>.jsonl, the single file of versions
// before 0.5, which is kept and read first). Each line holds its number and
// the SHA-256 of the line before it, across the files too, so a line taken
// out or changed shows when the log is read. With a public key each entry is
// sealed (AES-256-GCM, the AES key wrapped with RSA-OAEP): the program writes
// without the PIN, only the PIN's private key reads. Several programs may
// append at once: each append locks the file, reads its last line, writes.
public sealed class ChainLog(string path, RSA? sealWith = null)
{
    // The name the files are made from: <dir>\<name>.jsonl
    public string Path { get; } = path;
    public Func<DateTime> Clock { get; init; } = () => DateTime.Now;

    public sealed record Entry(long Seq, JsonNode? Data);
    public sealed record ReadResult(List<Entry> Entries, List<string> Problems, int Sealed);
    public sealed record LogFile(string File, string Month); // Month "" = the file from before 0.5

    static readonly string Zero = new('0', 64);
    static readonly object writeGate = new(); // writers in this program; the file lock for other programs

    public static string MonthFile(string path, string month)
    {
        var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!;
        return System.IO.Path.Combine(dir, System.IO.Path.GetFileNameWithoutExtension(path) + "-" + month + System.IO.Path.GetExtension(path));
    }

    public static string Month(DateTime t) => t.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    // Every file of the log, oldest first.
    public static List<LogFile> Files(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        var dir = System.IO.Path.GetDirectoryName(full)!;
        var list = new List<LogFile>();
        if (!Directory.Exists(dir)) return list;
        if (File.Exists(full)) list.Add(new(full, ""));
        var stem = System.IO.Path.GetFileNameWithoutExtension(full);
        var ext = System.IO.Path.GetExtension(full);
        var months = new List<LogFile>();
        foreach (var f in Directory.GetFiles(dir, stem + "-*" + ext))
        {
            var name = System.IO.Path.GetFileName(f);
            var m = name.Substring(stem.Length + 1, name.Length - stem.Length - 1 - ext.Length);
            if (System.Text.RegularExpressions.Regex.IsMatch(m, @"^\d{4}-\d{2}$")) months.Add(new(f, m));
        }
        list.AddRange(months.OrderBy(x => x.Month, StringComparer.Ordinal));
        return list;
    }

    public void Append(object entry)
    {
        var data = JsonSerializer.SerializeToNode(entry) ?? new JsonObject();
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
        lock (writeGate)
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                // This month's file; a later one if the clock went back, so the chain stays in order.
                var month = Month(Clock());
                var latest = Files(Path).LastOrDefault(f => f.Month != "");
                if (latest != null && string.CompareOrdinal(latest.Month, month) > 0) month = latest.Month;
                var target = MonthFile(Path, month);
                using var fs = new FileStream(target, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                var last = LastLine(fs) ?? LastBefore(Path, month);
                long seq = 1;
                string prev = Zero;
                if (last != null)
                {
                    var n = JsonNode.Parse(last)!;
                    seq = n["seq"]!.GetValue<long>() + 1;
                    prev = Hash(last);
                }
                var line = new JsonObject { ["seq"] = seq, ["prev"] = prev };
                if (sealWith != null)
                {
                    var plain = Encoding.UTF8.GetBytes(data.ToJsonString());
                    var key = RandomNumberGenerator.GetBytes(32);
                    var nonce = RandomNumberGenerator.GetBytes(12);
                    var ct = new byte[plain.Length];
                    var tag = new byte[16];
                    using (var gcm = new AesGcm(key, 16)) gcm.Encrypt(nonce, plain, ct, tag, Encoding.ASCII.GetBytes(seq + ":" + prev));
                    line["k"] = Convert.ToBase64String(sealWith.Encrypt(key, RSAEncryptionPadding.OaepSHA256));
                    line["n"] = Convert.ToBase64String(nonce);
                    line["c"] = Convert.ToBase64String([.. ct, .. tag]);
                    CryptographicOperations.ZeroMemory(key);
                }
                else line["d"] = data;
                var bytes = Encoding.UTF8.GetBytes(line.ToJsonString() + "\n");
                fs.Seek(0, SeekOrigin.End);
                fs.Write(bytes);
                fs.Flush(true);
                return;
            }
            catch (IOException) when (attempt < 40) { Thread.Sleep(50); } // another program is writing
        }
    }

    // The last line of the files before a month (the chain goes on from it).
    static string? LastBefore(string path, string month)
    {
        foreach (var f in Files(path).Where(f => string.CompareOrdinal(f.Month, month) < 0).Reverse())
        {
            using var fs = OpenRead(f.File);
            if (LastLine(fs) is string l) return l;
        }
        return null;
    }

    // Like Read, and the file from before 0.5 (no month) is read too when the
    // range reaches back to it.
    public static ReadResult ReadMonths(string path, RSA? privateKey, string? from, string? to)
    {
        var files = Files(path);
        bool old = from != null && files.Count > 0 && files[0].Month == "" && (files.Count == 1 || string.CompareOrdinal(files[1].Month, from) >= 0);
        return Read(path, privateKey, old ? null : from, to);
    }

    static FileStream OpenRead(string file)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
            catch (IOException) when (attempt < 40) { Thread.Sleep(50); } // being written
        }
    }

    // The last complete line, or null for an empty file.
    static string? LastLine(FileStream fs)
    {
        if (fs.Length == 0) return null;
        long end = fs.Length;
        int chunk = (int)Math.Min(end, 256 * 1024);
        var buf = new byte[chunk];
        fs.Seek(end - chunk, SeekOrigin.Begin);
        fs.ReadExactly(buf);
        var text = Encoding.UTF8.GetString(buf).TrimEnd('\n', '\r');
        int nl = text.LastIndexOf('\n');
        var line = nl >= 0 ? text[(nl + 1)..] : text;
        return line.Trim() == "" ? null : line;
    }

    static string Hash(string line) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(line))).ToLowerInvariant();

    // The entries of the months from..to ("2026-11", both included; null =
    // from the start / to the end), opened with the private key when the log
    // is sealed (null: the entries stay closed but the chain is still
    // checked). A range that starts after the first file goes on from the
    // last line before it.
    public static ReadResult Read(string path, RSA? privateKey = null, string? from = null, string? to = null)
    {
        var entries = new List<Entry>();
        var problems = new List<string>();
        int closed = 0;
        var all = Files(path);
        var files = all.Where(f => (from == null || (f.Month != "" && string.CompareOrdinal(f.Month, from) >= 0))
                                && (to == null || string.CompareOrdinal(f.Month, to) <= 0)).ToList();
        if (files.Count == 0) return new(entries, problems, 0);
        var lines = new List<string>();
        foreach (var f in files)
        {
            using var fs = OpenRead(f.File);
            using var r = new StreamReader(fs, Encoding.UTF8);
            lines.AddRange(r.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries));
        }
        long expect = 1;
        string prev = Zero;
        if (all.IndexOf(files[0]) > 0 && LastBefore(path, files[0].Month) is string before)
        {
            try { expect = JsonNode.Parse(before)!["seq"]!.GetValue<long>() + 1; prev = Hash(before); } catch { }
        }
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd('\r');
            JsonNode? n;
            try { n = JsonNode.Parse(line); } catch { problems.Add("บรรทัดที่อ่านไม่ได้หลังลำดับที่ " + (expect - 1)); continue; }
            long seq = n?["seq"]?.GetValue<long>() ?? -1;
            var p = n?["prev"]?.GetValue<string>() ?? "";
            if (seq != expect) problems.Add(seq > expect ? $"ลำดับที่ {expect}–{seq - 1} หายไป" : $"ลำดับที่ {seq} ซ้ำหรือผิดลำดับ");
            else if (p != prev) problems.Add($"ลำดับที่ {seq} ไม่ต่อกับรายการก่อนหน้า (มีการแก้ไข)");
            prev = Hash(line);
            expect = seq + 1;
            if (n?["d"] is JsonNode d) { entries.Add(new(seq, d.DeepClone())); continue; }
            if (privateKey == null) { closed++; entries.Add(new(seq, null)); continue; }
            try
            {
                var key = privateKey.Decrypt(Convert.FromBase64String(n!["k"]!.GetValue<string>()), RSAEncryptionPadding.OaepSHA256);
                var nonce = Convert.FromBase64String(n["n"]!.GetValue<string>());
                var c = Convert.FromBase64String(n["c"]!.GetValue<string>());
                var plain = new byte[c.Length - 16];
                using (var gcm = new AesGcm(key, 16)) gcm.Decrypt(nonce, c.AsSpan(0, plain.Length), c.AsSpan(plain.Length), plain, Encoding.ASCII.GetBytes(seq + ":" + p));
                entries.Add(new(seq, JsonNode.Parse(plain)));
            }
            catch
            {
                problems.Add($"ลำดับที่ {seq} เปิดอ่านไม่ได้ (ถูกแก้ไข หรือใช้กุญแจอื่น)");
                entries.Add(new(seq, null));
            }
        }
        return new(entries, problems, closed);
    }
}
