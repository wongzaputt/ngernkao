using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NgernKao.Client;

// Settings of this cashier PC: where NgernKaoServer is and this PC's key
// (kept encrypted for this Windows user, DPAPI), plus the shared settings.
public sealed class ClientConfig : LocalSettings
{
    public string ServerUrl { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string KeyProtected { get; set; } = "";

    public bool IsSet => ServerUrl != "" && KeyProtected != "";

    public string Key
    {
        get
        {
            if (KeyProtected == "") return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(KeyProtected), null, DataProtectionScope.CurrentUser)); }
            catch { return ""; }
        }
        set => KeyProtected = value == "" ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
    }

    public static ClientConfig Load() => Load<ClientConfig>();
}

public sealed class ServerException(string message) : Exception(message);

// Talks to NgernKaoServer. Every failure becomes a ServerException with a
// message for the cashier.
public sealed class ServerClient
{
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    readonly HttpClient http;
    readonly int wait;

    // A QR waits 8 seconds at most, so the cashier is not kept waiting.
    // Pairing and the connection test wait longer: the owner's PC may be
    // slow to answer the first time (waking up, starting the service).
    public const int PairSeconds = 30;

    public ServerClient(string url, string key = "", int seconds = 8)
    {
        wait = seconds;
        http = new HttpClient { BaseAddress = new Uri(url.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(seconds) };
        if (key != "") http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
        http.DefaultRequestHeaders.Add("X-NgernKao-Version", AppInfo.Version);
    }

    public static string Normalize(string url)
    {
        url = url.Trim().TrimEnd('/');
        if (url == "") return "";
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) url = "http://" + url;
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.IsDefaultPort && u.Scheme == "http" && !url[(url.IndexOf("//") + 2)..].Contains(':'))
            url += ":8766"; // the server's default port
        return url;
    }

    async Task<T> Send<T>(Func<Task<HttpResponseMessage>> call)
    {
        HttpResponseMessage r;
        try { r = await call(); }
        catch (TaskCanceledException) { throw new ServerException("เครื่องเจ้าของไม่ตอบ (เกิน " + wait + " วินาที) — ตรวจว่าเครื่องเจ้าของเปิดอยู่ โปรแกรม NgernKaoServer ทำงานอยู่ และที่อยู่ (IP) ถูกต้อง" +
            (wait >= PairSeconds ? " · ถ้ายังไม่ได้ ที่เครื่องเจ้าของคลิกขวาไอคอนในถาด → อนุญาตใน Windows Firewall" : "")); }
        catch (HttpRequestException e) { throw new ServerException("ติดต่อเครื่องเจ้าของไม่ได้ — ตรวจว่าเครื่องเจ้าของเปิดอยู่ โปรแกรม NgernKaoServer ทำงานอยู่ และอยู่ในเครือข่ายเดียวกัน (" + e.Message + ")"); }
        using (r)
        {
            if (!r.IsSuccessStatusCode)
            {
                string msg;
                try { msg = (await r.Content.ReadFromJsonAsync<Api.ErrorResponse>(Web))?.Error ?? ""; } catch { msg = ""; }
                throw new ServerException(msg != "" ? msg : "เครื่องเจ้าของตอบผิดพลาด (" + (int)r.StatusCode + ")");
            }
            if (typeof(T) == typeof(bool)) return (T)(object)true;
            return await r.Content.ReadFromJsonAsync<T>(Web) ?? throw new ServerException("เครื่องเจ้าของตอบไม่ครบ");
        }
    }

    public Task<Api.PairResponse> Pair(string code, string name) =>
        Send<Api.PairResponse>(() => http.PostAsJsonAsync("api/pair", new Api.PairRequest(code.Trim(), name.Trim(), Environment.MachineName, Environment.UserName, AppInfo.Version), Web));

    // doc: a bill number, to hear about the QRs made for it before.
    public Task<Api.InfoResponse> Info(string doc = "") =>
        Send<Api.InfoResponse>(() => http.GetAsync("api/info" + (doc.Trim() != "" ? "?doc=" + Uri.EscapeDataString(doc.Trim()) : "")));

    public Task<Api.QrResponse> Qr(Api.QrRequest r) => Send<Api.QrResponse>(() => http.PostAsJsonAsync("api/qr", r, Web));

    public async Task Close(string qrId)
    {
        try { await Send<bool>(() => http.PostAsync("api/qr/" + Uri.EscapeDataString(qrId) + "/close", null)); }
        catch (Exception e) { Log.Write("close not sent: " + e.Message); }
    }
}
