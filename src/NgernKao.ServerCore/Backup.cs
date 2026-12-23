using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace NgernKao.Server;

public sealed record BackupFile(string Name, long Size, DateTime Time);
public sealed record CopyResult(DateTime At, bool Ok, string Message)
{
    public bool Pending { get; init; } // handed to the tray icon, no answer yet
}

// The server's data in one zip a day (data.json and every log file), in
// <data folder>\backup (the last 30), and a copy in the folder the owner
// chose: a USB drive, a second disk or a share (the last 90). The owner can
// also download a zip from the admin page, and restore one there.
public static partial class Backup
{
    public const string Prefix = "ngernkao-server-";
    public const int KeepHere = 30, KeepThere = 90;

    public static string Dir(string dataFolder) => Path.Combine(dataFolder, "backup");

    [GeneratedRegex(@"^ngernkao-server-\d{4}-\d{2}-\d{2}-\d{6}(-[a-z]+)?\.zip$")]
    private static partial Regex NameRx();
    [GeneratedRegex(@"^log(-\d{4}-\d{2})?\.jsonl$")]
    private static partial Regex LogRx();

    public static bool ValidName(string name) => NameRx().IsMatch(name);

    // A folder on another PC or a NAS (\\server\share\…).
    public static bool IsShare(string folder) => folder.Trim().Trim('"').StartsWith(@"\\", StringComparison.Ordinal);

    // A folder inside one Windows user's own folders (C:\Users\…, OneDrive, Desktop):
    // other users of the PC cannot write there, and Windows Security may keep
    // programs out of Desktop and Documents. Null when the folder is fine.
    public static string? ProfileWarning(string folder)
    {
        var f = folder.Trim().Trim('"');
        if (f == "" || IsShare(f)) return null;
        if (!UsersRx().IsMatch(f) && f.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) < 0) return null;
        return "โฟลเดอร์นี้อยู่ในโฟลเดอร์ส่วนตัวของผู้ใช้ Windows (C:\\Users\\…) ผู้ใช้คนอื่นในเครื่องเขียนไม่ได้ และ Windows Security อาจกันโปรแกรมไม่ให้เขียนลง Desktop หรือ Documents" +
            " — ควรใช้โฟลเดอร์อย่าง D:\\NgernKaoBackup แฟลชไดรฟ์ หรือ NAS (\\\\NAS\\…)";
    }
    [GeneratedRegex(@"^[A-Za-z]:\\Users\\", RegexOptions.IgnoreCase)]
    private static partial Regex UsersRx();

    // Newest first.
    public static List<BackupFile> List(string dir)
    {
        if (!Directory.Exists(dir)) return [];
        return Directory.GetFiles(dir, Prefix + "*.zip")
            .Select(f => new FileInfo(f))
            .Where(f => ValidName(f.Name))
            .OrderByDescending(f => f.Name, StringComparer.Ordinal)
            .Select(f => new BackupFile(f.Name, f.Length, f.LastWriteTime))
            .ToList();
    }

    public static bool MadeToday(string dir) =>
        List(dir).Any(f => f.Name.StartsWith(Prefix + DateTime.Now.ToString("yyyy-MM-dd-"), StringComparison.Ordinal) && !f.Name.Contains("-before"));

    // A zip of everything now; its full path.
    public static string Make(Store store, string tag = "")
    {
        var dir = Dir(store.Folder);
        Directory.CreateDirectory(dir);
        var name = Prefix + DateTime.Now.ToString("yyyy-MM-dd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + (tag != "" ? "-" + tag : "") + ".zip";
        var path = Path.Combine(dir, name);
        var tmp = path + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
        using (var z = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("data.json").Open(), new UTF8Encoding(false)))
                w.Write(store.Snapshot());
            foreach (var f in ChainLog.Files(store.Log.Path))
            {
                using var src = OpenShared(f.File);
                using var dst = z.CreateEntry(Path.GetFileName(f.File)).Open();
                src.CopyTo(dst);
            }
        }
        File.Move(tmp, path, overwrite: true);
        Prune(dir, KeepHere);
        return path;
    }

    static FileStream OpenShared(string file)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); }
            catch (IOException) when (attempt < 40) { Thread.Sleep(50); } // a line is being written
        }
    }

    static void Prune(string dir, int keep)
    {
        foreach (var f in List(dir).Skip(keep))
            try { File.Delete(Path.Combine(dir, f.Name)); } catch { }
    }

    // Copies one zip to the owner's folder. A drive that is not there is not made.
    public static CopyResult CopyTo(string zip, string dest)
    {
        try
        {
            dest = dest.Trim().Trim('"');
            var root = Path.GetPathRoot(Path.GetFullPath(dest));
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                return new(DateTime.Now, false, "ไม่พบไดรฟ์หรือเครื่อง " + root + " (ไม่ได้เสียบ หรือเข้าไม่ได้)");
            Directory.CreateDirectory(dest);
            var target = Path.Combine(dest, Path.GetFileName(zip));
            File.Copy(zip, target + ".tmp", overwrite: true);
            File.Move(target + ".tmp", target, overwrite: true);
            Prune(dest, KeepThere);
            return new(DateTime.Now, true, "คัดลอก " + Path.GetFileName(zip) + " ไปที่ " + dest + " แล้ว");
        }
        catch (UnauthorizedAccessException)
        {
            return new(DateTime.Now, false, "ไม่มีสิทธิ์เขียนที่ " + dest +
                (IsShare(dest) ? " (บริการของ Windows เขียนลงเครื่องอื่นในเครือข่ายไม่ได้)" : ""));
        }
        catch (Exception e) { return new(DateTime.Now, false, "คัดลอกไปที่ " + dest + " ไม่ได้: " + e.Message); }
    }

    // The zips here that the owner's folder does not have yet (the newest 7), copied.
    public static CopyResult? Sync(string dir, string dest)
    {
        if (dest.Trim() == "") return null;
        CopyResult? last = null;
        HashSet<string> there;
        try { there = Directory.Exists(dest) ? Directory.GetFiles(dest, Prefix + "*.zip").Select(f => Path.GetFileName(f)).ToHashSet() : []; }
        catch (Exception e) { return new(DateTime.Now, false, "เปิด " + dest + " ไม่ได้: " + e.Message); }
        foreach (var f in List(dir).Take(7).Reverse())
        {
            if (there.Contains(f.Name)) continue;
            last = CopyTo(Path.Combine(dir, f.Name), dest);
            if (!last.Ok) break;
        }
        return last;
    }

    // Can a file be written there? For a test when every backup is there already.
    public static CopyResult Probe(string dest)
    {
        try
        {
            Directory.CreateDirectory(dest);
            var f = Path.Combine(dest, ".ngernkao-test");
            File.WriteAllText(f, "test");
            File.Delete(f);
            return new(DateTime.Now, true, "เขียนที่ " + dest + " ได้ และมีไฟล์สำรองล่าสุดแล้ว");
        }
        catch (Exception e) { return new(DateTime.Now, false, "เขียนที่ " + dest + " ไม่ได้: " + e.Message); }
    }

    // Puts a backup back: what is there now is kept first as a backup of
    // its own. Null = done; otherwise why not.
    public static string? Restore(Store store, Stream zip) => Restore(store, zip, out _);

    // kept: the zip of what was there before (in the backup folder of this PC).
    public static string? Restore(Store store, Stream zip, out string kept)
    {
        kept = "";
        string? json = null;
        var logs = new List<(string Name, byte[] Bytes)>();
        try
        {
            using var z = new ZipArchive(zip, ZipArchiveMode.Read);
            foreach (var e in z.Entries)
            {
                if (e.FullName == "data.json") { using var r = new StreamReader(e.Open(), Encoding.UTF8); json = r.ReadToEnd(); }
                else if (LogRx().IsMatch(e.FullName))
                {
                    using var ms = new MemoryStream();
                    using (var s = e.Open()) s.CopyTo(ms);
                    logs.Add((e.FullName, ms.ToArray()));
                }
            }
        }
        catch { return "เปิดไฟล์นี้ไม่ได้ — ต้องเป็นไฟล์ .zip ที่ได้จากการสำรองของ NgernKaoServer"; }
        var data = json == null ? null : Store.Parse(json);
        if (data == null) return "ไฟล์นี้ไม่ใช่ไฟล์สำรองของ NgernKaoServer (ไม่มี data.json)";
        if (data.Settings.AdminHash == "")
            return "ไฟล์นี้ทำไว้ก่อนตั้ง PIN ผู้ดูแล จึงไม่มีบัญชีหรือเครื่องที่จับคู่อยู่เลย — เลือกไฟล์ที่ใหม่กว่า";

        kept = Path.GetFileName(Make(store, "beforerestore"));
        foreach (var f in ChainLog.Files(store.Log.Path)) File.Delete(f.File);
        foreach (var (name, bytes) in logs) File.WriteAllBytes(Path.Combine(store.Folder, name), bytes);
        var file = Path.Combine(store.Folder, "data.json");
        File.WriteAllText(file + ".tmp", json!);
        File.Move(file + ".tmp", file, overwrite: true);
        store.Reload();
        return null;
    }
}
