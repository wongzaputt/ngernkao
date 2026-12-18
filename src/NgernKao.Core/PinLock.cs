using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NgernKao;

// The lock of the receiving accounts (the program for one PC): an RSA key
// made when the owner sets a 6-digit PIN. Its private half is kept only
// sealed with the PIN (PBKDF2-SHA256, AES-256-GCM) and, separately, with a
// recovery code shown once. Its public half is kept plain, so the program
// can check, at every QR, that the accounts were signed with the PIN, and
// seal each log entry so that only the PIN opens the log.
public sealed class LockData
{
    public int Version { get; set; } = 1;
    public int Iterations { get; set; }
    public string Salt { get; set; } = "";
    public string Sealed { get; set; } = "";
    public string RecoverySalt { get; set; } = "";
    public string RecoverySealed { get; set; } = "";
    public string PublicKey { get; set; } = ""; // SubjectPublicKeyInfo, base64
    public DateTime Created { get; set; }
}

public static class PinLock
{
    // Slow on purpose: a 6-digit PIN has only a million values, so each guess
    // must cost time. About half a second on a cashier PC.
    public static int Iterations = 600_000;
    const int RecoveryIterations = 100_000;
    const string CodeChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static bool ValidPin(string? pin) => pin is { Length: 6 } && pin.All(c => c is >= '0' and <= '9');

    // A new lock: the data to keep, the recovery code to show once, and the key.
    public static (LockData Data, string RecoveryCode, RSA Key) Create(string pin)
    {
        if (!ValidPin(pin)) throw new ArgumentException("PIN ต้องเป็นตัวเลข 6 หลัก");
        var key = RSA.Create(2048);
        var code = NewRecoveryCode();
        var d = new LockData { Iterations = Iterations, PublicKey = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()), Created = DateTime.Now };
        var priv = key.ExportPkcs8PrivateKey();
        (d.Salt, d.Sealed) = Seal(priv, pin, d.Iterations);
        (d.RecoverySalt, d.RecoverySealed) = Seal(priv, NormalizeCode(code), RecoveryIterations);
        CryptographicOperations.ZeroMemory(priv);
        return (d, code, key);
    }

    // The key, or null when the PIN is wrong.
    public static RSA? Unlock(LockData d, string pin) => ValidPin(pin) ? Open(d.Sealed, d.Salt, pin, d.Iterations) : null;

    public static RSA? UnlockWithRecovery(LockData d, string code) => Open(d.RecoverySealed, d.RecoverySalt, NormalizeCode(code), RecoveryIterations);

    // The same key under a new PIN (the recovery code stays the same).
    public static LockData ChangePin(LockData d, RSA key, string newPin)
    {
        if (!ValidPin(newPin)) throw new ArgumentException("PIN ต้องเป็นตัวเลข 6 หลัก");
        var priv = key.ExportPkcs8PrivateKey();
        var n = new LockData
        {
            Version = d.Version, Iterations = Iterations, PublicKey = d.PublicKey, Created = d.Created,
            RecoverySalt = d.RecoverySalt, RecoverySealed = d.RecoverySealed,
        };
        (n.Salt, n.Sealed) = Seal(priv, newPin, n.Iterations);
        CryptographicOperations.ZeroMemory(priv);
        return n;
    }

    public static RSA Public(LockData d)
    {
        var k = RSA.Create();
        k.ImportSubjectPublicKeyInfo(Convert.FromBase64String(d.PublicKey), out _);
        return k;
    }

    public static byte[] Sign(RSA key, byte[] data) => key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);

    public static bool Verify(LockData d, byte[] data, byte[] signature)
    {
        try
        {
            using var k = Public(d);
            return k.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        }
        catch { return false; }
    }

    static string NewRecoveryCode()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 20; i++)
        {
            if (i > 0 && i % 5 == 0) sb.Append('-');
            sb.Append(CodeChars[RandomNumberGenerator.GetInt32(CodeChars.Length)]);
        }
        return sb.ToString();
    }

    // Spaces, dashes and case do not matter when the code is typed back.
    static string NormalizeCode(string code) => new string((code ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

    static (string Salt, string Sealed) Seal(byte[] data, string secret, int iterations)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var k = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret), salt, iterations, HashAlgorithmName.SHA256, 32);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var ct = new byte[data.Length];
        var tag = new byte[16];
        using (var gcm = new AesGcm(k, 16)) gcm.Encrypt(nonce, data, ct, tag);
        CryptographicOperations.ZeroMemory(k);
        return (Convert.ToBase64String(salt), Convert.ToBase64String([.. nonce, .. ct, .. tag]));
    }

    static RSA? Open(string sealedB64, string saltB64, string secret, int iterations)
    {
        try
        {
            var blob = Convert.FromBase64String(sealedB64);
            var k = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret), Convert.FromBase64String(saltB64), iterations, HashAlgorithmName.SHA256, 32);
            var priv = new byte[blob.Length - 28];
            using (var gcm = new AesGcm(k, 16)) gcm.Decrypt(blob.AsSpan(0, 12), blob.AsSpan(12, priv.Length), blob.AsSpan(12 + priv.Length, 16), priv);
            CryptographicOperations.ZeroMemory(k);
            var key = RSA.Create();
            key.ImportPkcs8PrivateKey(priv, out _);
            CryptographicOperations.ZeroMemory(priv);
            return key;
        }
        catch { return null; } // wrong PIN: the tag does not match
    }
}

// The receiving accounts with the signature made with the PIN's key.
public sealed class SignedAccounts
{
    public List<Account> Accounts { get; set; } = [];
    public string Signature { get; set; } = "";

    // What is signed: name, detail and PromptPay ID of each account, in order.
    public static byte[] Canonical(IEnumerable<Account> accounts) =>
        JsonSerializer.SerializeToUtf8Bytes(accounts.Select(a => new[] { a.Name, a.Detail, a.PromptPayId }).ToArray());

    public static SignedAccounts Make(List<Account> accounts, RSA key) =>
        new() { Accounts = accounts, Signature = Convert.ToBase64String(PinLock.Sign(key, Canonical(accounts))) };

    public bool IsValid(LockData lockData)
    {
        try { return PinLock.Verify(lockData, Canonical(Accounts), Convert.FromBase64String(Signature)); }
        catch { return false; }
    }

    // Four characters that change whenever the key or any account changes:
    // shown on the screens and the slip, so the owner sees a reset or a new account.
    public static string Fingerprint(LockData lockData, IEnumerable<Account> accounts)
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var h = SHA256.HashData([.. Encoding.ASCII.GetBytes(lockData.PublicKey), (byte)'\n', .. Canonical(accounts)]);
        return new string(Enumerable.Range(0, 4).Select(i => chars[h[i] % chars.Length]).ToArray());
    }
}
