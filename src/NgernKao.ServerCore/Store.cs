using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NgernKao.Server;

public sealed class SrvAccount
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Detail { get; set; } = "";
    public string PromptPayId { get; set; } = "";
    public bool Enabled { get; set; } = true;
}

// A cashier PC paired with this server. Its key is kept only as a hash.
public sealed class Device
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string KeyHash { get; set; } = "";
    public List<string> AccountIds { get; set; } = [];
    public string DefaultAccountId { get; set; } = "";
    // The QR only on this PC's tablets: none on the cashier's screen, the
    // extra screen or the slip.
    public bool TabletOnly { get; set; }
    public bool Revoked { get; set; }
    public DateTime Created { get; set; }
    public DateTime LastSeen { get; set; }
    public string Version { get; set; } = "";
    public string Machine { get; set; } = "";
    public string User { get; set; } = "";
}

// A tablet showing one cashier PC's customer screen. Its key is in its link.
public sealed class Tablet
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string KeyHash { get; set; } = "";
    public DateTime Created { get; set; }
}

public sealed class ServerSettings
{
    public int Port { get; set; } = Store.DefaultPort;
    public decimal MaxAmount { get; set; } = 200_000m;
    public string ShopName { get; set; } = "";
    public string AdminSalt { get; set; } = "";
    public string AdminHash { get; set; } = "";
    public int AdminIterations { get; set; }
    // A second copy of each daily backup: a USB drive, a second disk or a share ("" = none).
    public string BackupFolder { get; set; } = "";
    public bool CheckUpdates { get; set; } = true;
    // The Express data folder as the cashier PCs open it (for the items beside the QR), and whether to show them.
    public string ExpressFolder { get; set; } = "";
    public bool ShowItems { get; set; } = true;
}

public sealed class ServerData
{
    public List<SrvAccount> Accounts { get; set; } = [];
    public List<Device> Devices { get; set; } = [];
    public List<Tablet> Tablets { get; set; } = [];
    public ServerSettings Settings { get; set; } = new();
}

// Everything the server keeps, in one folder (on the owner's PC:
// %ProgramData%\NgernKaoServer): data.json, written whole and atomically,
// and log.jsonl, the chained log of every QR and every change.
public sealed class Store
{
    public const int DefaultPort = 8766;
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    readonly object gate = new();
    readonly string file;
    ServerData data;
    DateTime lastSave = DateTime.MinValue;

    public string Folder { get; }
    public ChainLog Log { get; }

    public Store(string folder)
    {
        Folder = folder;
        Directory.CreateDirectory(folder);
        file = Path.Combine(folder, "data.json");
        Log = new ChainLog(Path.Combine(folder, "log.jsonl"));
        data = Peek(folder);
    }

    // The data as it is on disk, for a program that only looks (the tray icon beside the service).
    public static ServerData Peek(string folder)
    {
        var f = Path.Combine(folder, "data.json");
        return File.Exists(f) ? JsonSerializer.Deserialize<ServerData>(File.ReadAllText(f)) ?? new() : new();
    }

    // data.json as it is now, for a backup.
    public string Snapshot() { lock (gate) return JsonSerializer.Serialize(data, Json); }

    // After a restore: data.json read again.
    public void Reload() { lock (gate) data = Peek(Folder); }

    public static ServerData? Parse(string json)
    {
        try { return JsonSerializer.Deserialize<ServerData>(json); } catch { return null; }
    }

    public T Read<T>(Func<ServerData, T> f) { lock (gate) return f(data); }

    public void Write(Action<ServerData> f)
    {
        lock (gate)
        {
            f(data);
            SaveLocked();
        }
    }

    // LastSeen and such: saved at most once a minute.
    public void Touch(Action<ServerData> f)
    {
        lock (gate)
        {
            f(data);
            if (DateTime.UtcNow - lastSave > TimeSpan.FromMinutes(1)) SaveLocked();
        }
    }

    void SaveLocked()
    {
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(data, Json));
        File.Move(tmp, file, overwrite: true);
        lastSave = DateTime.UtcNow;
    }

    public static string NewId(string prefix) => prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();

    // A key: 32 letters and digits that read clearly.
    public static string NewKey(string prefix)
    {
        const string chars = "abcdefghjkmnpqrstuvwxyz23456789";
        return prefix + new string(Enumerable.Range(0, 32).Select(_ => chars[RandomNumberGenerator.GetInt32(chars.Length)]).ToArray());
    }

    // Keys are long and random: a plain SHA-256 is enough to keep only a hash.
    public static string HashKey(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();

    public static bool SameHash(string a, string b) =>
        a.Length == b.Length && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

    // The admin PIN (6 digits), PBKDF2-SHA256.
    public static (string Salt, string Hash, int Iterations) HashPin(string pin)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        int it = PinLock.Iterations;
        return (Convert.ToBase64String(salt), Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), salt, it, HashAlgorithmName.SHA256, 32)), it);
    }

    public static bool CheckPin(ServerSettings s, string pin)
    {
        if (s.AdminHash == "" || !PinLock.ValidPin(pin)) return false;
        var h = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pin), Convert.FromBase64String(s.AdminSalt), s.AdminIterations, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(h, Convert.FromBase64String(s.AdminHash));
    }
}
