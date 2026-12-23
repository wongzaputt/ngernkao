using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace NgernKao.Server;

public sealed class ServerOptions
{
    public required string DataFolder { get; init; }
    // "http://0.0.0.0:8766" on the owner's PC; "http://127.0.0.1:0" in tests.
    public string? Urls { get; init; }
    // Draws a QR as SVG (QRCoder in the program; anything in tests).
    public required Func<string, string> QrSvg { get; init; }
    public string Version { get; init; } = "";
    // Reads a QR in a picture (the shop QR from the bank's app); null = none found.
    public Func<byte[], string?>? ReadQr { get; init; }
    // The daily backup and the daily look for a new release (off in tests).
    public bool Background { get; init; } = true;
    // E.g. run as a Windows service.
    public Action<WebApplicationBuilder>? Configure { get; init; }
}

// What the background jobs found, for the admin page.
public sealed class ServerStatus
{
    public CopyResult? Copy;
    // A share the service may not write to: the tray icon (the owner's own
    // Windows account) is asked to copy, and tells how it went.
    public volatile bool TrayCopyWanted;
    public DateTime TrayLastSeen;
    public string BackupError = "";
    public UpdateCheck.Release? Update;
    public DateTime UpdateChecked;
}

// NgernKaoServer: the receiving accounts, the cashier PCs and their tablets,
// and the log, all on the owner's PC.
//  /admin…   the owner's pages: only from this PC (localhost), after the PIN
//  /api/…    the cashier PCs: each with its own key
//  /t/…      the tablets: each with the key in its link
public static class ServerApp
{
    public static WebApplication Build(ServerOptions o)
    {
        var b = WebApplication.CreateSlimBuilder();
        b.Logging.ClearProviders();
        b.WebHost.UseUrls(o.Urls ?? "http://0.0.0.0:" + Store.DefaultPort);
        b.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 1 << 20);
        o.Configure?.Invoke(b);
        var app = b.Build();
        var store = new Store(o.DataFolder);
        var status = new ServerStatus();
        Map(app, store, new TabletHub(), o, status);
        if (o.Background)
            app.Lifetime.ApplicationStarted.Register(() => _ = Task.Run(() => Jobs(store, o, status, app.Lifetime.ApplicationStopping)));
        return app;
    }

    // Every half hour: today's backup if there is none yet, its copy in the
    // owner's folder, and once a day a look for a new release.
    static async Task Jobs(Store store, ServerOptions o, ServerStatus st, CancellationToken stop)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), stop); } catch { return; }
        while (!stop.IsCancellationRequested)
        {
            try { DailyBackup(store, st); } catch (Exception e) { st.BackupError = e.Message; }
            if (store.Read(d => d.Settings.CheckUpdates) && DateTime.Now - st.UpdateChecked > TimeSpan.FromHours(20))
            {
                var r = await UpdateCheck.Latest(stop);
                if (r != null) { st.Update = r; st.UpdateChecked = DateTime.Now; }
                else st.UpdateChecked = DateTime.Now.AddHours(-18); // offline: again in two hours
            }
            try { await Task.Delay(TimeSpan.FromMinutes(30), stop); } catch { return; }
        }
    }

    public static void DailyBackup(Store store, ServerStatus st)
    {
        var dir = Backup.Dir(store.Folder);
        if (store.Read(d => d.Settings.AdminHash) == "") return; // nothing to keep before the owner sets a PIN
        if (!Backup.MadeToday(dir)) { Backup.Make(store); st.BackupError = ""; }
        var dest = store.Read(d => d.Settings.BackupFolder);
        if (dest == "") return;
        var r = Backup.Sync(dir, dest);
        if (r != null) st.Copy = r;
        if (r is { Ok: false } && Backup.IsShare(dest)) st.TrayCopyWanted = true;
    }

    // ---- small helpers ----

    static IResult Error(int status, string message) => Results.Json(new Api.ErrorResponse(message), statusCode: status);

    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    static async Task<T?> Body<T>(HttpContext c)
    {
        try { return await JsonSerializer.DeserializeAsync<T>(c.Request.Body, Web); }
        catch { return default; }
    }

    // From this PC only. The Host header must say so too, so a web page
    // elsewhere cannot reach the admin pages through the owner's browser.
    static bool Local(HttpContext c)
    {
        var ip = c.Connection.RemoteIpAddress;
        if (ip == null || !IPAddress.IsLoopback(ip)) return false;
        var host = c.Request.Host.Host;
        return host is "localhost" or "127.0.0.1" or "[::1]" or "::1";
    }

    static string Mask(string id) => Account.MaskOf(id);

    static string Shop(ServerData d) =>
        d.Settings.ShopName != "" ? d.Settings.ShopName : d.Accounts.FirstOrDefault(a => a.Enabled)?.Name ?? "เงินเข้า";

    static CopyResult TrayPending(string folder) =>
        new(DateTime.Now, false, "บริการของ Windows เขียนลง " + folder + " ไม่ได้ — ส่งให้ไอคอนเงินเข้าในถาดคัดลอกแทน (ต้องมีคนล็อกอินเครื่องนี้อยู่) รอสักครู่...") { Pending = true };

    static void Map(WebApplication app, Store store, TabletHub hub, ServerOptions o, ServerStatus status)
    {
        var sessions = new ConcurrentDictionary<string, DateTime>();
        var pairCodes = new ConcurrentDictionary<string, DateTime>();
        int pairFails = 0;
        DateTime pairFailsSince = DateTime.UtcNow;
        int pinFails = 0;
        DateTime pinWaitUntil = DateTime.MinValue;

        // The QRs of each bill in the last two months, for the repeat warning.
        var repeats = new RepeatIndex();
        void LoadRepeats()
        {
            var x = new RepeatIndex();
            var since = DateTime.Now.AddDays(-RepeatIndex.KeepDays);
            foreach (var e in ChainLog.ReadMonths(store.Log.Path, null, ChainLog.Month(since), null).Entries)
            {
                if (e.Data is not JsonObject d || d["type"]?.ToString() != "qr") continue;
                if (!DateTime.TryParseExact(d["at"]?.ToString(), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) || at < since) continue;
                x.Add(d["doc"]?.ToString(), at, d["amount"]?.GetValue<decimal>() ?? 0, d["deviceName"]?.ToString() ?? "");
            }
            repeats = x;
        }
        LoadRepeats();

        void Log(string type, object data, HttpContext? c = null)
        {
            var e = new JsonObject { ["type"] = type, ["at"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) };
            foreach (var kv in JsonSerializer.SerializeToNode(data, Web)!.AsObject()) e[kv.Key] = kv.Value?.DeepClone();
            store.Log.Append(e);
        }

        // ---------------- the owner's pages ----------------

        bool Admin(HttpContext c) =>
            Local(c) && c.Request.Cookies.TryGetValue("ngk_admin", out var t) && sessions.TryGetValue(t, out var until) && until > DateTime.UtcNow;

        // Every change needs this header: a form on another site cannot send it.
        bool Posted(HttpContext c) => c.Request.Headers["X-NgernKao"] == "1";

        app.Use(async (c, next) =>
        {
            var p = c.Request.Path.Value ?? "";
            if (p == "/" || p.StartsWith("/admin"))
            {
                if (!Local(c)) { c.Response.StatusCode = 403; await c.Response.WriteAsync("หน้าผู้ดูแลเปิดได้จากเครื่องนี้เท่านั้น (http://localhost)"); return; }
                c.Response.Headers["X-Frame-Options"] = "DENY";
                c.Response.Headers["Cache-Control"] = "no-store";
            }
            if (p.StartsWith("/admin/api/") && !p.EndsWith("/state") && !p.EndsWith("/login") && !p.EndsWith("/setup") && !Admin(c))
            { c.Response.StatusCode = 401; await c.Response.WriteAsJsonAsync(new Api.ErrorResponse("เข้าสู่ระบบก่อน")); return; }
            if (p.StartsWith("/admin/api/") && c.Request.Method != "GET" && !Posted(c))
            { c.Response.StatusCode = 400; return; }
            await next();
        });

        app.MapGet("/", () => Results.Redirect("/admin"));
        app.MapGet("/favicon.ico", () => Results.NoContent());
        app.MapGet("/admin", () => Results.Content(AdminPage.Html, "text/html; charset=utf-8"));

        app.MapGet("/admin/api/state", (HttpContext c) => Results.Json(new
        {
            setup = store.Read(d => d.Settings.AdminHash == ""),
            loggedIn = Admin(c),
            version = o.Version,
        }));

        void StartSession(HttpContext c)
        {
            var t = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            sessions[t] = DateTime.UtcNow.AddHours(8);
            c.Response.Cookies.Append("ngk_admin", t, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/admin", MaxAge = TimeSpan.FromHours(8) });
        }

        app.MapPost("/admin/api/setup", async (HttpContext c) =>
        {
            var r = await Body<JsonObject>(c);
            var pin = r?["pin"]?.GetValue<string>() ?? "";
            if (!PinLock.ValidPin(pin)) return Error(400, "PIN ต้องเป็นตัวเลข 6 หลัก");
            bool done = false;
            store.Write(d =>
            {
                if (d.Settings.AdminHash != "") return;
                (d.Settings.AdminSalt, d.Settings.AdminHash, d.Settings.AdminIterations) = Store.HashPin(pin);
                done = true;
            });
            if (!done) return Error(409, "ตั้ง PIN ไว้แล้ว");
            Log("admin-pin-set", new { });
            StartSession(c);
            return Results.Ok();
        });

        app.MapPost("/admin/api/login", async (HttpContext c) =>
        {
            if (DateTime.UtcNow < pinWaitUntil)
                return Error(429, "ใส่ PIN ผิดหลายครั้ง รออีก " + Math.Ceiling((pinWaitUntil - DateTime.UtcNow).TotalMinutes) + " นาที");
            var r = await Body<JsonObject>(c);
            var pin = r?["pin"]?.GetValue<string>() ?? "";
            if (!Store.CheckPin(store.Read(d => d.Settings), pin))
            {
                if (++pinFails >= 5) { pinWaitUntil = DateTime.UtcNow.AddMinutes(5 * Math.Pow(2, Math.Min(6, pinFails - 5))); }
                Log("admin-login-failed", new { });
                return Error(403, "PIN ไม่ถูกต้อง");
            }
            pinFails = 0;
            StartSession(c);
            return Results.Ok();
        });

        app.MapPost("/admin/api/logout", (HttpContext c) =>
        {
            if (c.Request.Cookies.TryGetValue("ngk_admin", out var t)) sessions.TryRemove(t, out _);
            c.Response.Cookies.Delete("ngk_admin", new CookieOptions { Path = "/admin" });
            return Results.Ok();
        });

        app.MapPost("/admin/api/pin", async (HttpContext c) =>
        {
            var r = await Body<JsonObject>(c);
            string old = r?["old"]?.GetValue<string>() ?? "", pin = r?["pin"]?.GetValue<string>() ?? "";
            if (!Store.CheckPin(store.Read(d => d.Settings), old)) return Error(403, "PIN เดิมไม่ถูกต้อง");
            if (!PinLock.ValidPin(pin)) return Error(400, "PIN ใหม่ต้องเป็นตัวเลข 6 หลัก");
            store.Write(d => (d.Settings.AdminSalt, d.Settings.AdminHash, d.Settings.AdminIterations) = Store.HashPin(pin));
            Log("admin-pin-changed", new { });
            return Results.Ok();
        });

        app.MapGet("/admin/api/data", (HttpContext c) => store.Read(d => Results.Json(new
        {
            version = o.Version,
            settings = new { d.Settings.Port, d.Settings.MaxAmount, d.Settings.ShopName, d.Settings.BackupFolder, d.Settings.CheckUpdates, d.Settings.ExpressFolder, d.Settings.ShowItems },
            backup = new
            {
                folder = Backup.Dir(store.Folder),
                folderWarning = Backup.ProfileWarning(d.Settings.BackupFolder),
                files = Backup.List(Backup.Dir(store.Folder)).Take(10),
                copy = status.Copy, error = status.BackupError,
                tray = DateTime.Now - status.TrayLastSeen < TimeSpan.FromMinutes(1),
            },
            update = d.Settings.CheckUpdates && status.Update != null && UpdateCheck.IsNewer(status.Update.Version, o.Version) ? status.Update : null,
            accounts = d.Accounts.Select(a => new { a.Id, a.Name, a.Detail, a.PromptPayId, a.Enabled, mask = Mask(a.PromptPayId) }),
            devices = d.Devices.Where(x => !x.Revoked).Select(x => new
            {
                x.Id, x.Name, x.AccountIds, x.DefaultAccountId, x.TabletOnly, x.Created, x.LastSeen, x.Version, x.Machine, x.User,
                tabletsOnline = hub.Count(x.Id),
                tablets = d.Tablets.Where(t => t.DeviceId == x.Id).Select(t => new { t.Id, t.Name, t.Created }),
            }),
            pairCodes = pairCodes.Where(kv => kv.Value > DateTime.UtcNow).Select(kv => new { code = kv.Key, expires = kv.Value.ToLocalTime() }),
            links = TabletServer.LinkList(d.Settings.Port, "KEY", "/t/").Select(l => new { url = l.Url.Replace("?k=KEY", ""), label = TabletServer.Label(l), lan = l.Lan }),
        }, Web)));

        app.MapPost("/admin/api/accounts", async (HttpContext c) =>
        {
            var r = await Body<SrvAccount>(c);
            if (r == null || (r.Name ?? "").Trim() == "") return Error(400, "ใส่ชื่อบัญชี");
            if (!Payee.TryNormalize(r.PromptPayId, out var digits, out var why)) return Error(400, why);
            SrvAccount? before = null;
            string id = r.Id;
            store.Write(d =>
            {
                var a = d.Accounts.FirstOrDefault(x => x.Id == r.Id && r.Id != "");
                if (a == null)
                {
                    a = new SrvAccount { Id = Store.NewId("a") };
                    d.Accounts.Add(a);
                    // A new account: every PC may use it, unless the owner says otherwise.
                    foreach (var dev in d.Devices) dev.AccountIds.Add(a.Id);
                }
                else before = new SrvAccount { Name = a.Name, Detail = a.Detail, PromptPayId = a.PromptPayId, Enabled = a.Enabled };
                a.Name = r.Name.Trim();
                a.Detail = (r.Detail ?? "").Trim();
                a.PromptPayId = digits;
                a.Enabled = r.Enabled;
                id = a.Id;
            });
            Log(before == null ? "account-added" : "account-changed", new
            {
                id, name = r.Name.Trim(), mask = Mask(digits), enabled = r.Enabled,
                before = before == null ? null : new { before.Name, mask = Mask(before.PromptPayId), before.Enabled },
            });
            return Results.Json(new { id });
        });

        app.MapDelete("/admin/api/accounts/{id}", (string id) =>
        {
            SrvAccount? gone = null;
            store.Write(d =>
            {
                gone = d.Accounts.FirstOrDefault(a => a.Id == id);
                if (gone == null) return;
                d.Accounts.Remove(gone);
                foreach (var dev in d.Devices)
                {
                    dev.AccountIds.Remove(id);
                    if (dev.DefaultAccountId == id) dev.DefaultAccountId = "";
                }
            });
            if (gone == null) return Error(404, "ไม่พบบัญชี");
            Log("account-removed", new { id, gone.Name, mask = Mask(gone.PromptPayId) });
            return Results.Ok();
        });

        app.MapGet("/admin/api/accounts/{id}/test", (string id) =>
        {
            var a = store.Read(d => d.Accounts.FirstOrDefault(x => x.Id == id));
            if (a == null) return Error(404, "ไม่พบบัญชี");
            return Results.Json(new { svg = o.QrSvg(Payee.Payload(a.PromptPayId, 1m)) });
        });

        app.MapPost("/admin/api/pair-code", () =>
        {
            string code;
            do code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("000000"); while (pairCodes.ContainsKey(code));
            pairCodes[code] = DateTime.UtcNow.AddMinutes(10);
            pairFails = 0;
            return Results.Json(new { code, expires = pairCodes[code].ToLocalTime() });
        });

        app.MapPost("/admin/api/devices/{id}", async (string id, HttpContext c) =>
        {
            var r = await Body<Device>(c);
            if (r == null) return Error(400, "ข้อมูลไม่ครบ");
            bool found = false;
            store.Write(d =>
            {
                var dev = d.Devices.FirstOrDefault(x => x.Id == id && !x.Revoked);
                if (dev == null) return;
                found = true;
                if ((r.Name ?? "").Trim() != "") dev.Name = r.Name!.Trim();
                dev.AccountIds = (r.AccountIds ?? []).Where(a => d.Accounts.Any(x => x.Id == a)).Distinct().ToList();
                dev.DefaultAccountId = dev.AccountIds.Contains(r.DefaultAccountId ?? "") ? r.DefaultAccountId! : "";
                dev.TabletOnly = r.TabletOnly;
            });
            if (!found) return Error(404, "ไม่พบเครื่อง");
            Log("device-changed", new { id, r.Name, r.AccountIds, r.TabletOnly });
            return Results.Ok();
        });

        app.MapPost("/admin/api/devices/{id}/revoke", (string id) =>
        {
            string name = "";
            store.Write(d =>
            {
                var dev = d.Devices.FirstOrDefault(x => x.Id == id);
                if (dev == null) return;
                dev.Revoked = true;
                dev.KeyHash = "";
                name = dev.Name;
                d.Tablets.RemoveAll(t => t.DeviceId == id);
            });
            hub.Drop(id);
            Log("device-revoked", new { id, name });
            return Results.Ok();
        });

        app.MapPost("/admin/api/devices/{id}/tablets", async (string id, HttpContext c) =>
        {
            var r = await Body<JsonObject>(c);
            var name = (r?["name"]?.GetValue<string>() ?? "").Trim();
            var key = Store.NewKey("t_");
            int port = 0;
            bool ok = false;
            store.Write(d =>
            {
                if (!d.Devices.Any(x => x.Id == id && !x.Revoked)) return;
                d.Tablets.Add(new Tablet { Id = Store.NewId("t"), Name = name == "" ? "แท็บเล็ต" : name, DeviceId = id, KeyHash = Store.HashKey(key), Created = DateTime.Now });
                port = d.Settings.Port;
                ok = true;
            });
            if (!ok) return Error(404, "ไม่พบเครื่อง");
            Log("tablet-added", new { device = id, name });
            // A QR for every address, the shop network first: a tablet off the VPN cannot open a Tailscale address.
            var links = TabletServer.LinkList(port, key, "/t/");
            return Results.Json(new { links = links.Select(l => new { url = l.Url, label = TabletServer.Label(l), lan = l.Lan, svg = o.QrSvg(l.Url) }) });
        });

        app.MapDelete("/admin/api/tablets/{id}", (string id) =>
        {
            string dev = "";
            store.Write(d =>
            {
                var t = d.Tablets.FirstOrDefault(x => x.Id == id);
                if (t == null) return;
                dev = t.DeviceId;
                d.Tablets.Remove(t);
            });
            if (dev != "") hub.Drop(dev); // the others reconnect by themselves
            Log("tablet-removed", new { id, device = dev });
            return Results.Ok();
        });

        app.MapPost("/admin/api/settings", async (HttpContext c) =>
        {
            var r = await Body<ServerSettings>(c);
            if (r == null) return Error(400, "ข้อมูลไม่ครบ");
            if (r.MaxAmount <= 0 || r.MaxAmount > PromptPay.MaxAmount) return Error(400, "เพดานยอดต้องมากกว่า 0 และไม่เกิน " + Money.Baht(PromptPay.MaxAmount));
            if (r.Port is < 1024 or > 65535) return Error(400, "พอร์ตต้องอยู่ระหว่าง 1024–65535");
            var folder = (r.BackupFolder ?? "").Trim().Trim('"');
            if (folder != "" && !Path.IsPathFullyQualified(folder)) return Error(400, "โฟลเดอร์สำรองต้องเป็นที่อยู่เต็ม เช่น E:\\สำรองเงินเข้า หรือ \\\\NAS\\backup\\ngernkao");
            if (folder != "" && Path.GetFullPath(folder).StartsWith(Path.GetFullPath(store.Folder), StringComparison.OrdinalIgnoreCase))
                return Error(400, "โฟลเดอร์สำรองต้องอยู่นอกโฟลเดอร์ข้อมูลของโปรแกรม");
            var express = (r.ExpressFolder ?? "").Trim().Trim('"');
            if (express != "" && !Path.IsPathFullyQualified(express)) return Error(400, "โฟลเดอร์ข้อมูล Express ต้องเป็นที่อยู่เต็ม เช่น \\\\SERVER\\EXPRESS\\DATA\\COMPANY69");
            bool moved = false;
            store.Write(d =>
            {
                d.Settings.MaxAmount = r.MaxAmount;
                d.Settings.ShopName = (r.ShopName ?? "").Trim();
                moved = d.Settings.Port != r.Port;
                d.Settings.Port = r.Port;
                d.Settings.BackupFolder = folder;
                d.Settings.CheckUpdates = r.CheckUpdates;
                d.Settings.ExpressFolder = express;
                d.Settings.ShowItems = r.ShowItems;
            });
            Log("settings-changed", new { r.MaxAmount, r.ShopName, r.Port, backupFolder = folder, r.CheckUpdates, expressFolder = express, r.ShowItems });
            // The owner's folder is tried at once, so a wrong one shows now rather than tomorrow.
            CopyResult? copy = null;
            if (folder != "")
            {
                var dir = Backup.Dir(store.Folder);
                var zip = Backup.List(dir).FirstOrDefault() is { } f ? Path.Combine(dir, f.Name) : Backup.Make(store);
                status.Copy = copy = Backup.CopyTo(zip, folder);
                if (!copy.Ok && Backup.IsShare(folder)) { status.TrayCopyWanted = true; status.Copy = copy = TrayPending(folder); }
            }
            return Results.Json(new { copy, moved, warning = Backup.ProfileWarning(folder) });
        });

        app.MapPost("/admin/api/payee", async (HttpContext c) =>
        {
            var r = await Body<PayeeRequest>(c) ?? new(null);
            if (!Payee.IsShopQr(r.Value))
                return PromptPay.TryNormalize(r.Value, out var d, out PromptPayKind _, out var w) ? Results.Json(new { summary = "พร้อมเพย์ " + d }, Web) : Error(400, w);
            var q = ShopQr.Parse(r.Value, out var why);
            return q == null ? Error(400, why) : Results.Json(new { summary = q.Summary }, Web);
        });

        // The picture itself is the body.
        app.MapPost("/admin/api/read-qr", async (HttpContext c) =>
        {
            if (o.ReadQr == null) return Error(400, "เครื่องนี้อ่าน QR จากรูปไม่ได้ — วางข้อความ QR แทน");
            var size = c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (size is { IsReadOnly: false }) size.MaxRequestBodySize = 20 << 20;
            using var ms = new MemoryStream();
            await c.Request.Body.CopyToAsync(ms);
            var text = ms.Length == 0 ? null : o.ReadQr(ms.ToArray());
            if (text == null) return Error(400, "หา QR ในรูปไม่เจอ — ลองครอปรูปให้เหลือแต่ QR หรือใช้รูปที่ชัดกว่านี้");
            if (!ShopQr.Looks(text)) return Error(400, "QR ในรูปไม่ใช่ QR รับเงิน (ไม่ขึ้นต้นด้วย 000201)");
            return Results.Json(new { text }, Web);
        });

        // The tray icon beside the service, from this PC only (under /admin: localhost only, no PIN session).
        app.MapGet("/admin/tray/backup", () =>
        {
            status.TrayLastSeen = DateTime.Now;
            var dest = store.Read(d => d.Settings.BackupFolder);
            bool now = status.TrayCopyWanted;
            status.TrayCopyWanted = false;
            return Results.Json(new { dest, now }, Web);
        });
        app.MapPost("/admin/tray/backup", async (HttpContext c) =>
        {
            if (!Posted(c)) return Results.StatusCode(400);
            var r = await Body<TrayCopy>(c);
            if (r == null) return Results.StatusCode(400);
            status.Copy = new CopyResult(DateTime.Now, r.Ok, (r.Message ?? "") + " (โดยไอคอนในถาด)");
            return Results.Ok();
        });

        app.MapPost("/admin/api/backup", () =>
        {
            string zip;
            try { zip = Backup.Make(store); status.BackupError = ""; }
            catch (Exception e) { status.BackupError = e.Message; return Error(500, "สำรองข้อมูลไม่ได้: " + e.Message); }
            var folder = store.Read(d => d.Settings.BackupFolder);
            if (folder != "")
            {
                status.Copy = Backup.CopyTo(zip, folder);
                if (!status.Copy.Ok && Backup.IsShare(folder)) { status.TrayCopyWanted = true; status.Copy = TrayPending(folder); }
            }
            return Results.Json(new { name = Path.GetFileName(zip), copy = folder != "" ? status.Copy : null });
        });

        app.MapGet("/admin/api/backup/{name}", (string name) =>
        {
            var f = Path.Combine(Backup.Dir(store.Folder), name);
            if (!Backup.ValidName(name) || !File.Exists(f)) return Error(404, "ไม่พบไฟล์สำรอง");
            return Results.File(File.ReadAllBytes(f), "application/zip", name);
        });

        // The zip itself is the body; the PIN again, since this replaces everything.
        app.MapPost("/admin/api/restore", async (HttpContext c) =>
        {
            if (!Store.CheckPin(store.Read(d => d.Settings), c.Request.Headers["X-NgernKao-Pin"].ToString()))
            {
                Log("admin-login-failed", new { });
                return Error(403, "PIN ไม่ถูกต้อง");
            }
            var size = c.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (size is { IsReadOnly: false }) size.MaxRequestBodySize = 1L << 30;
            using var ms = new MemoryStream();
            await c.Request.Body.CopyToAsync(ms);
            if (ms.Length == 0) return Error(400, "ไม่มีไฟล์");
            ms.Position = 0;
            var before = store.Read(d => d.Devices.Select(x => x.Id).ToList());
            var why = Backup.Restore(store, ms, out var kept);
            if (why != null) return Error(400, why);
            var dest = store.Read(d => d.Settings.BackupFolder);
            if (dest != "")
            {
                // the copy of what was there goes to the owner's folder too
                var r = Backup.Sync(Backup.Dir(store.Folder), dest);
                if (r != null) status.Copy = r;
                if (r is { Ok: false } && Backup.IsShare(dest)) { status.TrayCopyWanted = true; status.Copy = TrayPending(dest); }
            }
            foreach (var id in before) hub.Drop(id);
            LoadRepeats();
            Log("backup-restored", new { file = Uri.UnescapeDataString(c.Request.Headers["X-NgernKao-File"].ToString()), kept });
            return Results.Json(new { kept }, Web);
        });

        app.MapGet("/admin/api/log", (HttpContext c) =>
        {
            var (rows, problems, total) = LogRows(store, c.Request.Query["from"], c.Request.Query["to"]);
            return Results.Json(new { rows, problems, total }, Web);
        });

        app.MapGet("/admin/api/log.csv", (HttpContext c) =>
        {
            var (rows, _, _) = LogRows(store, c.Request.Query["from"], c.Request.Query["to"]);
            var sb = new StringBuilder("\uFEFFลำดับ,เวลา,ประเภท,เครื่อง,ผู้ใช้ Windows,เลขที่บิล,ยอด,บัญชี,พร้อมเพย์,รายละเอียด\r\n");
            string Q(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
            foreach (var r in rows)
                sb.Append(string.Join(",", r.Seq, Q(r.At), Q(r.Type), Q(r.Device), Q(r.User), Q(r.Doc),
                    r.Amount?.ToString("0.00", CultureInfo.InvariantCulture) ?? "", Q(r.Account), Q(r.Mask), Q(r.Detail))).Append("\r\n");
            return Results.File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv; charset=utf-8", "ngernkao-log.csv");
        });

        // ---------------- the cashier PCs ----------------

        Device? DeviceOf(HttpContext c)
        {
            var auth = c.Request.Headers.Authorization.ToString();
            if (!auth.StartsWith("Bearer ")) return null;
            var h = Store.HashKey(auth[7..].Trim());
            var dev = store.Read(d => d.Devices.FirstOrDefault(x => !x.Revoked && x.KeyHash != "" && Store.SameHash(x.KeyHash, h)));
            if (dev != null) store.Touch(_ => dev.LastSeen = DateTime.Now);
            return dev;
        }

        app.MapPost("/api/pair", async (HttpContext c) =>
        {
            var r = await Body<Api.PairRequest>(c);
            if (r == null) return Error(400, "ข้อมูลไม่ครบ");
            // Ten wrong codes in ten minutes: no pairing until the owner makes a new code.
            if (DateTime.UtcNow - pairFailsSince > TimeSpan.FromMinutes(10)) { pairFails = 0; pairFailsSince = DateTime.UtcNow; }
            if (pairFails >= 10) return Error(429, "ใส่รหัสจับคู่ผิดหลายครั้ง ให้เจ้าของสร้างรหัสใหม่ที่เครื่องเจ้าของ");
            var code = (r.Code ?? "").Trim();
            if (!pairCodes.TryRemove(code, out var until) || until < DateTime.UtcNow)
            {
                pairFails++;
                return Error(403, "รหัสจับคู่ไม่ถูกต้องหรือหมดอายุ");
            }
            var key = Store.NewKey("ngk_");
            var dev = new Device
            {
                Id = Store.NewId("d"),
                Name = string.IsNullOrWhiteSpace(r.Name) ? (r.Machine ?? "เครื่องแคชเชียร์") : r.Name.Trim(),
                KeyHash = Store.HashKey(key),
                Created = DateTime.Now, LastSeen = DateTime.Now,
                Version = r.Version ?? "", Machine = r.Machine ?? "", User = r.User ?? "",
            };
            store.Write(d =>
            {
                dev.AccountIds = d.Accounts.Select(a => a.Id).ToList();
                d.Devices.Add(dev);
            });
            Log("device-paired", new { id = dev.Id, dev.Name, dev.Machine, dev.User, ip = c.Connection.RemoteIpAddress?.ToString() });
            return Results.Json(new Api.PairResponse(dev.Id, dev.Name, key), Web);
        });

        List<SrvAccount> Usable(ServerData d, Device dev) =>
            d.Accounts.Where(a => a.Enabled && dev.AccountIds.Contains(a.Id)).ToList();

        app.MapGet("/api/info", (HttpContext c) =>
        {
            var dev = DeviceOf(c);
            if (dev == null) return Error(401, "เครื่องนี้ยังไม่ได้จับคู่กับเครื่องเจ้าของ หรือถูกยกเลิกแล้ว");
            var v = c.Request.Headers["X-NgernKao-Version"].ToString();
            if (v != "") store.Touch(_ => dev.Version = v);
            var seen = repeats.Of(c.Request.Query["doc"]).Select(h => new Api.SeenView(h.At, h.Amount, h.Where)).ToList();
            return store.Read(d => Results.Json(new Api.InfoResponse(dev.Id, dev.Name,
                Usable(d, dev).Select(a => new Api.AccountView(a.Id, a.Name, a.Detail, Mask(a.PromptPayId))).ToList(),
                dev.DefaultAccountId, dev.TabletOnly, d.Settings.MaxAmount, hub.Count(dev.Id), Shop(d), seen, d.Settings.ExpressFolder, d.Settings.ShowItems), Web));
        });

        app.MapPost("/api/qr", async (HttpContext c) =>
        {
            var dev = DeviceOf(c);
            if (dev == null) return Error(401, "เครื่องนี้ยังไม่ได้จับคู่กับเครื่องเจ้าของ หรือถูกยกเลิกแล้ว");
            var r = await Body<Api.QrRequest>(c);
            if (r == null) return Error(400, "ข้อมูลไม่ครบ");
            var (acc, max, shop) = store.Read(d => (Usable(d, dev).FirstOrDefault(a => a.Id == r.AccountId), d.Settings.MaxAmount, Shop(d)));
            if (acc == null) return Error(403, "เครื่องนี้ใช้บัญชีนี้ไม่ได้ (เจ้าของปิดหรือเอาออกแล้ว)");
            if (r.Amount <= 0 || r.Amount != Math.Round(r.Amount, 2)) return Error(400, "ยอดเงินไม่ถูกต้อง");
            if (r.Amount > max) return Error(400, "ยอด " + Money.Baht(r.Amount) + " บาท เกินเพดานที่เจ้าของตั้งไว้ (" + Money.Baht(max) + " บาท)");
            string Cut(string? s, int n) => (s ?? "").Length > n ? s![..n] : s ?? "";
            var doc = Cut(r.DocNo, 30);
            var note = Cut(r.Note, 60);
            var payload = Payee.Payload(acc.PromptPayId, r.Amount);
            var qrId = Store.NewId("q");
            int repeat = repeats.Add(doc, DateTime.Now, r.Amount, dev.Name);
            Log("qr", new
            {
                id = qrId, device = dev.Id, deviceName = dev.Name, user = Cut(r.User, 60), machine = Cut(r.Machine, 60),
                doc, amount = r.Amount, account = acc.Id, accountName = acc.Name, mask = Mask(acc.PromptPayId), tabletOnly = dev.TabletOnly, repeat,
            });
            var bill = r.Bill != null && r.Bill.Net == r.Amount ? Api.FromDto(r.Bill) : null;
            hub.Show(dev.Id, TabletScreen.Qr(acc.Name, acc.Detail, r.Amount, note, o.QrSvg(payload), bill));
            return Results.Json(new Api.QrResponse(qrId, dev.TabletOnly ? null : payload, r.Amount, acc.Name, acc.Detail, dev.TabletOnly, hub.Count(dev.Id), repeat), Web);
        });

        app.MapPost("/api/qr/{id}/close", (string id, HttpContext c) =>
        {
            var dev = DeviceOf(c);
            if (dev == null) return Error(401, "เครื่องนี้ยังไม่ได้จับคู่");
            var shop = store.Read(Shop);
            var seq = hub.Show(dev.Id, TabletScreen.Thanks(shop));
            hub.After(dev.Id, seq, TimeSpan.FromSeconds(3), () => TabletScreen.Idle(store.Read(Shop)));
            return Results.Ok();
        });

        // ---------------- the tablets ----------------

        Tablet? TabletOf(HttpContext c)
        {
            var k = c.Request.Query["k"].ToString();
            if (k == "") return null;
            var h = Store.HashKey(k);
            return store.Read(d => d.Tablets.FirstOrDefault(t => Store.SameHash(t.KeyHash, h) && d.Devices.Any(x => x.Id == t.DeviceId && !x.Revoked)));
        }

        // "/t" and "/t/" are one route; the page needs the slash for its "events" link.
        app.MapGet("/t/", (HttpContext c) =>
            !(c.Request.Path.Value ?? "").EndsWith("/") ? Results.Redirect("/t/" + c.Request.QueryString)
            : TabletOf(c) == null ? Results.Content(TabletPage.Forbidden, "text/html; charset=utf-8", statusCode: 403)
            : Results.Content(TabletPage.Html, "text/html; charset=utf-8"));

        app.MapGet("/t/events", async (HttpContext c) =>
        {
            var t = TabletOf(c);
            if (t == null) { c.Response.StatusCode = 403; return; }
            c.Response.Headers.ContentType = "text/event-stream; charset=utf-8";
            c.Response.Headers.CacheControl = "no-cache, no-store";
            c.Response.Headers["X-Accel-Buffering"] = "no";
            var (ch, now) = hub.Join(t.DeviceId, TabletScreen.Idle(store.Read(Shop)));
            var stop = c.RequestAborted;
            try
            {
                await c.Response.WriteAsync("retry: 2000\n\ndata: " + now + "\n\n", stop);
                await c.Response.Body.FlushAsync(stop);
                while (!stop.IsCancellationRequested)
                {
                    using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    wait.CancelAfter(TimeSpan.FromSeconds(15));
                    string text;
                    try
                    {
                        if (!await ch.Reader.WaitToReadAsync(wait.Token)) break; // dropped
                        text = "data: " + await ch.Reader.ReadAsync(stop) + "\n\n";
                    }
                    catch (OperationCanceledException) when (!stop.IsCancellationRequested) { text = "event: ping\ndata: 1\n\n"; }
                    await c.Response.WriteAsync(text, stop);
                    await c.Response.Body.FlushAsync(stop);
                }
            }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            finally { hub.Leave(t.DeviceId, ch); }
        });
    }

    static string TypeName(string t) => t switch
    {
        "qr" => "QR",
        "account-added" or "account-changed" or "account-removed" => "บัญชี",
        "device-paired" or "device-changed" or "device-revoked" => "เครื่อง",
        "tablet-added" or "tablet-removed" => "แท็บเล็ต",
        "settings-changed" => "ตั้งค่า",
        "admin-pin-set" or "admin-pin-changed" or "admin-login-failed" => "PIN",
        "backup-restored" => "กู้คืน",
        _ => t,
    };

    public sealed record PayeeRequest(string? Value);
    public sealed record TrayCopy(bool Ok, string? Message);
    public sealed record LogRow(long Seq, string At, string Type, string Device, string User, string Doc, decimal? Amount, string Account, string Mask, string Detail);

    // The log between two dates (yyyy-MM-dd, both included), with the chain's problems.
    static (List<LogRow> Rows, List<string> Problems, int Total) LogRows(Store store, string? from, string? to)
    {
        string f = string.IsNullOrEmpty(from) ? "0000" : from, t = string.IsNullOrEmpty(to) ? "9999" : to + " 99";
        // Only the months asked for: a shop's log grows by thousands of lines a month.
        var r = ChainLog.ReadMonths(store.Log.Path, null, f.Length >= 7 ? f[..7] : null, t.Length >= 7 && t != "9999" ? t[..7] : null);
        var rows = new List<LogRow>();
        foreach (var e in r.Entries)
        {
            if (e.Data is not JsonObject d) continue;
            string S(string k) => d[k]?.ToString() ?? "";
            var at = S("at");
            if (string.CompareOrdinal(at, f) < 0 || string.CompareOrdinal(at, t) > 0) continue;
            var type = S("type");
            decimal? amount = type == "qr" && d["amount"] is JsonNode a ? a.GetValue<decimal>() : null;
            string B(string k) => d["before"]?[k]?.ToString() ?? "";
            var detail = type switch
            {
                "qr" => string.Join(" · ", new[]
                {
                    d["repeat"] is JsonNode n && n.GetValue<int>() > 1 ? "⚠ QR ซ้ำบิลเดิม ครั้งที่ " + n.GetValue<int>() : "",
                    d["tabletOnly"]?.GetValue<bool>() == true ? "สแกนจากแท็บเล็ตเท่านั้น" : "",
                }.Where(x => x != "")),
                "account-added" => "เพิ่มบัญชี " + S("name") + " " + S("mask") + (S("enabled") == "false" ? " (ปิด)" : ""),
                "account-changed" => "แก้บัญชี " + S("name") + " " + S("mask") + (S("enabled") == "false" ? " (ปิด)" : "") + " — เดิม " + B("name") + " " + B("mask") + (B("enabled") == "false" ? " (ปิด)" : ""),
                "account-removed" => "ลบบัญชี " + S("name") + " " + S("mask"),
                "device-paired" => "จับคู่เครื่อง " + S("name") + " (" + S("machine") + ", " + S("user") + ", " + S("ip") + ")",
                "device-changed" => "แก้การตั้งค่าเครื่อง " + S("name") + (S("tabletOnly") == "true" ? " · สแกนจากแท็บเล็ตเท่านั้น" : ""),
                "device-revoked" => "ยกเลิกเครื่อง " + S("name"),
                "tablet-added" => "เพิ่มแท็บเล็ต " + S("name"),
                "tablet-removed" => "เอาแท็บเล็ตออก",
                "settings-changed" => "ตั้งค่า: เพดาน " + S("maxAmount") + " · ชื่อร้าน " + S("shopName") + " · พอร์ต " + S("port") +
                                      (S("backupFolder") != "" ? " · สำรองไปที่ " + S("backupFolder") : ""),
                "backup-restored" => "กู้คืนข้อมูลจากไฟล์สำรอง " + S("file") + (S("kept") != "" ? " · ข้อมูลก่อนกู้คืนอยู่ในไฟล์ " + S("kept") : ""),
                "admin-pin-set" => "ตั้ง PIN ผู้ดูแล",
                "admin-pin-changed" => "เปลี่ยน PIN ผู้ดูแล",
                "admin-login-failed" => "ใส่ PIN ผู้ดูแลผิด",
                _ => "",
            };
            var device = type == "qr" ? S("deviceName") : "";
            rows.Add(new(e.Seq, at, TypeName(type), device, S("user"), S("doc"), amount, S("accountName"), S("mask"), detail));
        }
        return (rows, r.Problems, r.Entries.Count);
    }
}
