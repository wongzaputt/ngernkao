using System.Security.Cryptography;
using System.Text.Json;

namespace NgernKao;

// The receiving accounts of this PC, locked with the owner's 6-digit PIN,
// in %ProgramData%\NgernKao (shared by every Windows user, and kept when
// the program is updated or config.json is deleted):
//   lock.json      the PIN lock (PinLock): the public key, the sealed private key
//   accounts.json  the accounts, signed with the PIN's key
//   tries.json     wrong PINs and the wait that follows them
//   repeat.json    the bills that had a QR in the last 62 days (RepeatIndex)
//   qr-log-<yyyy-MM>.jsonl  every QR and every change, one file a month,
//                  sealed: opened with the PIN
// Before a PIN is set (version 0.2 and new PCs), the accounts are in this
// user's config.json and the program says that they are not locked.
static class Vault
{
    static string Dir => AppInfo.SharedDir;
    static string LockFile => Path.Combine(Dir, "lock.json");
    static string AccountsFile => Path.Combine(Dir, "accounts.json");
    static string TriesFile => Path.Combine(Dir, "tries.json");
    public static string LogFile => Path.Combine(Dir, "qr-log.jsonl");
    // Bill numbers and amounts of the last QRs, not sealed: read at every QR, without the PIN.
    public static string RepeatFile => Path.Combine(Dir, "repeat.json");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static bool IsLocked => File.Exists(LockFile);

    public static LockData? Lock()
    {
        try { return File.Exists(LockFile) ? JsonSerializer.Deserialize<LockData>(File.ReadAllText(LockFile)) : null; }
        catch { return null; }
    }

    // The accounts to use now. Problem is set when the lock exists but the
    // accounts do not match its signature: then no QR is made.
    public sealed record Current(List<Account> Accounts, bool Locked, string Fingerprint, string Problem);

    public static Current Read(Config cfg)
    {
        if (!File.Exists(LockFile)) return new(cfg.Accounts, false, "", "");
        var l = Lock();
        if (l == null) return new([], true, "", "อ่านข้อมูลล็อกบัญชีรับเงินไม่ได้ (lock.json เสียหาย)");
        SignedAccounts? s = null;
        try { s = File.Exists(AccountsFile) ? JsonSerializer.Deserialize<SignedAccounts>(File.ReadAllText(AccountsFile)) : null; } catch { }
        if (s == null || !s.IsValid(l))
            return new([], true, "", "บัญชีรับเงินถูกแก้ไขหรือลบโดยไม่ได้ใช้ PIN — ไม่สร้าง QR\nเจ้าของต้องเปิดหน้าตั้งค่า ปลดล็อกด้วย PIN แล้วบันทึกบัญชีใหม่");
        return new(s.Accounts, true, SignedAccounts.Fingerprint(l, s.Accounts), "");
    }

    static void Write(string file, object o)
    {
        Directory.CreateDirectory(Dir);
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(o, o.GetType(), Json));
        File.Move(tmp, file, overwrite: true);
    }

    // First lock: the accounts move from config.json to the vault. Returns
    // the recovery code to show once.
    public static string Create(string pin, List<Account> accounts)
    {
        var (data, code, key) = PinLock.Create(pin);
        using (key)
        {
            Write(LockFile, data);
            Write(AccountsFile, SignedAccounts.Make(accounts, key));
        }
        Append(new { type = "locked", accounts = accounts.Select(a => new { a.Name, mask = a.Masked }) });
        return code;
    }

    public static void Save(List<Account> accounts, RSA key, List<Account> before)
    {
        Write(AccountsFile, SignedAccounts.Make(accounts, key));
        Append(new
        {
            type = "accounts-changed",
            before = before.Select(a => new { a.Name, mask = a.Masked }),
            after = accounts.Select(a => new { a.Name, mask = a.Masked }),
        });
    }

    public static void ChangePin(RSA key, string newPin)
    {
        var l = Lock() ?? throw new InvalidOperationException("ยังไม่ได้ตั้ง PIN");
        Write(LockFile, PinLock.ChangePin(l, key, newPin));
        Append(new { type = "pin-changed" });
    }

    // Forgot both the PIN and the recovery code: the lock and the accounts
    // go; the old log is kept aside (it can no longer be opened).
    public static void Reset()
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        foreach (var f in new[] { LockFile, AccountsFile, TriesFile })
            if (File.Exists(f)) File.Delete(f);
        foreach (var f in ChainLog.Files(LogFile))
            File.Move(f.File, Path.Combine(Dir, "qr-log" + (f.Month != "" ? "-" + f.Month : "") + "-" + stamp + ".closed.jsonl"));
    }

    // ---- wrong PINs: 5 tries, then a wait that doubles ----

    sealed class Tries { public int Fails { get; set; } public DateTime Until { get; set; } }

    static Tries ReadTries()
    {
        try { return File.Exists(TriesFile) ? JsonSerializer.Deserialize<Tries>(File.ReadAllText(TriesFile)) ?? new() : new(); }
        catch { return new(); }
    }

    // How long to wait before the next try (zero = may try now).
    public static TimeSpan Wait()
    {
        var t = ReadTries();
        return t.Until > DateTime.UtcNow ? t.Until - DateTime.UtcNow : TimeSpan.Zero;
    }

    // The key, or null (a wrong PIN, counted).
    public static RSA? Unlock(string pin, bool recovery = false)
    {
        if (Wait() > TimeSpan.Zero) return null;
        var l = Lock();
        if (l == null) return null;
        var key = recovery ? PinLock.UnlockWithRecovery(l, pin) : PinLock.Unlock(l, pin);
        var t = ReadTries();
        if (key == null)
        {
            t.Fails++;
            if (t.Fails >= 5) t.Until = DateTime.UtcNow.AddMinutes(5 * Math.Pow(2, Math.Min(8, t.Fails - 5)));
            try { Write(TriesFile, t); } catch { }
            try { Append(new { type = "pin-wrong", recovery }); } catch { }
        }
        else if (t.Fails > 0) { try { Write(TriesFile, new Tries()); } catch { } }
        return key;
    }

    // ---- the sealed log ----

    public static void Append(object entry)
    {
        var l = Lock();
        if (l == null) return; // no PIN yet: nothing to seal with
        using var pub = PinLock.Public(l);
        var o = JsonSerializer.SerializeToNode(entry)!.AsObject();
        o["at"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        o["user"] = Environment.UserName;
        o["machine"] = Environment.MachineName;
        new ChainLog(LogFile, pub).Append(o);
    }
}
