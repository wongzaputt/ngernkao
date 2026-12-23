using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NgernKao;
using NgernKao.Server;

// NgernKaoServer started for real on a free port, driven like the owner's
// browser, a cashier PC and a tablet would.
static class ServerTests
{
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static async Task Run(Action<bool, string> check)
    {
        var dir = Path.Combine(Path.GetTempPath(), "ngk-server-" + Guid.NewGuid().ToString("N"));
        await using var app = ServerApp.Build(new ServerOptions { DataFolder = dir, Urls = "http://127.0.0.1:0", QrSvg = p => "<svg>" + p + "</svg>", Version = "test", Background = false, ReadQr = b => Encoding.UTF8.GetString(b) == "PICTURE" ? ShopQrSample.Text : null });
        await app.StartAsync();
        var url = app.Urls.First();
        var port = new Uri(url).Port;
        try
        {
            await Steps(check, url, port, dir);
        }
        finally
        {
            await app.StopAsync();
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    static HttpClient Admin(string url)
    {
        var h = new HttpClientHandler { CookieContainer = new CookieContainer(), UseCookies = true };
        var c = new HttpClient(h) { BaseAddress = new Uri(url.Replace("127.0.0.1", "localhost")) };
        c.DefaultRequestHeaders.Add("X-NgernKao", "1");
        return c;
    }

    static async Task<JsonNode?> Json(HttpResponseMessage r) => JsonNode.Parse(await r.Content.ReadAsStringAsync());

    static async Task Steps(Action<bool, string> check, string url, int port, string dir)
    {
        var admin = Admin(url);
        // localhost resolves to ::1 or 127.0.0.1; the server listens on 127.0.0.1 only.
        admin.BaseAddress = new Uri(url);
        var adminHost = new Uri(url.Replace("127.0.0.1", "localhost"));
        HttpRequestMessage A(HttpMethod m, string path, object? body = null)
        {
            var q = new HttpRequestMessage(m, path);
            q.Headers.Host = "localhost:" + port;
            if (body != null) q.Content = JsonContent.Create(body);
            return q;
        }

        // ---- the owner's pages ----
        var st = await Json(await admin.SendAsync(A(HttpMethod.Get, "/admin/api/state")));
        check(st!["setup"]!.GetValue<bool>(), "server: first run asks for the admin PIN");
        var evil = new HttpRequestMessage(HttpMethod.Get, "/admin/api/state");
        evil.Headers.Host = "evil.example:" + port;
        check((await admin.SendAsync(evil)).StatusCode == HttpStatusCode.Forbidden, "server: admin refused for another Host name");
        check((await admin.SendAsync(A(HttpMethod.Get, "/admin/api/data"))).StatusCode == HttpStatusCode.Unauthorized, "server: data needs login");
        check(!(await admin.SendAsync(A(HttpMethod.Post, "/admin/api/setup", new { pin = "12345" }))).IsSuccessStatusCode, "server: PIN must be 6 digits");
        check((await admin.SendAsync(A(HttpMethod.Post, "/admin/api/setup", new { pin = "246810" }))).IsSuccessStatusCode, "server: admin PIN set");
        check(!(await admin.SendAsync(A(HttpMethod.Post, "/admin/api/setup", new { pin = "111111" }))).IsSuccessStatusCode, "server: PIN cannot be set twice");
        var noHeader = A(HttpMethod.Post, "/admin/api/pair-code");
        var bare = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() }) { BaseAddress = new Uri(url) };
        check(!(await bare.SendAsync(noHeader)).IsSuccessStatusCode, "server: change without session refused");

        // a second browser must log in
        var other = Admin(url);
        check((await other.SendAsync(A(HttpMethod.Post, "/admin/api/login", new { pin = "000000" }))).StatusCode == HttpStatusCode.Forbidden, "server: wrong PIN refused");
        check((await other.SendAsync(A(HttpMethod.Post, "/admin/api/login", new { pin = "246810" }))).IsSuccessStatusCode, "server: right PIN logs in");

        var a1 = await Json(await admin.SendAsync(A(HttpMethod.Post, "/admin/api/accounts", new { name = "ร้านตัวอย่าง", detail = "ธนาคารตัวอย่าง", promptPayId = "081-234-5678", enabled = true })));
        var acc1 = a1!["id"]!.GetValue<string>();
        check((await admin.SendAsync(A(HttpMethod.Post, "/admin/api/accounts", new { name = "x", promptPayId = "123", enabled = true }))).StatusCode == HttpStatusCode.BadRequest, "server: bad PromptPay refused");
        var a2 = await Json(await admin.SendAsync(A(HttpMethod.Post, "/admin/api/accounts", new { name = "บัญชีสอง", detail = "", promptPayId = "0105512399991", enabled = true })));
        // a shop QR: read from a picture, checked, kept, the 1-baht test made from it
        var pic = A(HttpMethod.Post, "/admin/api/read-qr");
        pic.Content = new ByteArrayContent(Encoding.UTF8.GetBytes("PICTURE"));
        var read = await Json(await admin.SendAsync(pic));
        check(read!["text"]!.GetValue<string>() == ShopQrSample.Text, "server: shop QR read from a picture");
        var nopic = A(HttpMethod.Post, "/admin/api/read-qr");
        nopic.Content = new ByteArrayContent(Encoding.UTF8.GetBytes("CAT"));
        check((await admin.SendAsync(nopic)).StatusCode == HttpStatusCode.BadRequest, "server: no QR in the picture");
        var sum = await Json(await admin.SendAsync(A(HttpMethod.Post, "/admin/api/payee", new { value = ShopQrSample.Text })));
        check(sum!["summary"]!.GetValue<string>().Contains("Biller 099999999999901"), "server: shop QR summary");
        check((await admin.SendAsync(A(HttpMethod.Post, "/admin/api/payee", new { value = ShopQrSample.Text[..^1] + "Z" }))).StatusCode == HttpStatusCode.BadRequest, "server: broken shop QR refused");
        var a3 = await Json(await admin.SendAsync(A(HttpMethod.Post, "/admin/api/accounts", new { name = "QR ร้าน", detail = "", promptPayId = ShopQrSample.Text, enabled = true })));
        var a3id = a3!["id"]!.GetValue<string>();
        var t3 = await Json(await admin.SendAsync(A(HttpMethod.Get, "/admin/api/accounts/" + a3id + "/test")));
        check(t3!["svg"]!.GetValue<string>().Contains("30") && t3["svg"]!.GetValue<string>().Contains("54041.00") && t3["svg"]!.GetValue<string>().Contains("A000000677010112"), "server: 1-baht test from the shop QR");
        var acc3 = (await Json(await admin.SendAsync(A(HttpMethod.Get, "/admin/api/data"))))!["accounts"]!.AsArray().First(x => x!["id"]!.GetValue<string>() == a3id)!;
        check(acc3["mask"]!.GetValue<string>() == "QR ร้านค้า ···0001", "server: shop QR masked");
        check((await admin.SendAsync(A(HttpMethod.Delete, "/admin/api/accounts/" + a3id))).IsSuccessStatusCode, "server: shop QR account removed");
        var acc2 = a2!["id"]!.GetValue<string>();
        var test = await Json(await admin.SendAsync(A(HttpMethod.Get, "/admin/api/accounts/" + acc1 + "/test")));
        check(test!["svg"]!.GetValue<string>().Contains(PromptPay.Payload("0812345678", 1m)), "server: test QR of 1 baht");

        // ---- pairing a cashier PC ----
        var cashier = new HttpClient { BaseAddress = new Uri(url) };
        var bad = await cashier.PostAsJsonAsync("/api/pair", new Api.PairRequest("000000", "POS1", "PC1", "staff", "0.3.0"));
        check(bad.StatusCode == HttpStatusCode.Forbidden, "server: wrong pairing code refused");
        var code = (await Json(await admin.SendAsync(A(HttpMethod.Post, "/admin/api/pair-code"))))!["code"]!.GetValue<string>();
        var pair = await (await cashier.PostAsJsonAsync("/api/pair", new Api.PairRequest(code, "POS1", "PC1", "staff", "0.3.0"))).Content.ReadFromJsonAsync<Api.PairResponse>(Web);
        check(pair != null && pair.Key.StartsWith("ngk_"), "server: paired");
        var again = await cashier.PostAsJsonAsync("/api/pair", new Api.PairRequest(code, "POS2", "PC2", "staff", "0.3.0"));
        check(again.StatusCode == HttpStatusCode.Forbidden, "server: a pairing code works once");
        check(!File.ReadAllText(Path.Combine(dir, "data.json")).Contains(pair!.Key), "server: the device key is not stored");

        cashier.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", pair.Key);
        var info = await cashier.GetFromJsonAsync<Api.InfoResponse>("/api/info", Web);
        check(info!.Accounts.Count == 2 && info.Accounts.All(a => !a.Mask.Contains("12345678") && a.Mask != ""), "server: cashier sees masked accounts only");
        check(!(await cashier.GetStringAsync("/api/info")).Contains("0812345678"), "server: no PromptPay ID reaches the cashier");

        // ---- a QR ----
        var bill = Api.ToDto(ExpressData.Sample());
        var qrRes = await cashier.PostAsJsonAsync("/api/qr", new Api.QrRequest(acc1, 3800m, "1S6900000", "1S6900000", "staff", "PC1", "0.3.0", bill));
        var qr = await qrRes.Content.ReadFromJsonAsync<Api.QrResponse>(Web);
        check(qr!.Payload == PromptPay.Payload("0812345678", 3800m) && qr.Title == "ร้านตัวอย่าง", "server: QR made from the server's account");
        var over = await cashier.PostAsJsonAsync("/api/qr", new Api.QrRequest(acc1, 300000m, "", "", "", "", "", null));
        check(over.StatusCode == HttpStatusCode.BadRequest, "server: over the limit refused");
        var odd = await cashier.PostAsJsonAsync("/api/qr", new Api.QrRequest(acc1, 1.005m, "", "", "", "", "", null));
        check(odd.StatusCode == HttpStatusCode.BadRequest, "server: amount with 3 decimals refused");
        var made = await cashier.PostAsJsonAsync("/api/qr", new Api.QrRequest("a-none", 10m, "", "", "", "", "", null));
        check(made.StatusCode == HttpStatusCode.Forbidden, "server: unknown account refused");

        // the owner takes account 2 away from this PC
        var dev = (await Json(await admin.SendAsync(A(HttpMethod.Get, "/admin/api/data"))))!["devices"]![0]!;
        var devId = dev["id"]!.GetValue<string>();
        check((await admin.SendAsync(A(HttpMethod.Post, "/admin/api/devices/" + devId, new { name = "POS1", accountIds = new[] { acc1 }, defaultAccountId = acc1, tabletOnly = false }))).IsSuccessStatusCode, "server: device settings saved");
        var taken = await cashier.PostAsJsonAsync("/api/qr", new Api.QrRequest(acc2, 10m, "", "", "", "", "", null));
        check(taken.StatusCode == HttpStatusCode.Forbidden, "server: an account taken from this PC is refused");
        info = await cashier.GetFromJsonAsync<Api.InfoResponse>("/api/info", Web);
        check(info!.Accounts.Count == 1 && info.DefaultAccountId == acc1, "server: info follows the owner's choice");

        // ---- a tablet ----
        var tab = await Json(await admin.SendAsync(A(HttpMethod.Post, "/admin/api/devices/" + devId + "/tablets", new { name = "iPad" })));
        var link = tab!["links"]![0]!["url"]!.GetValue<string>();
        check(tab["links"]![0]!["svg"]!.GetValue<string>().Contains(link), "server: a QR for each tablet link");
        var tkey = link[(link.IndexOf("?k=") + 3)..];
        var tablet = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(20) };
        check((await tablet.GetAsync("/t/?k=wrong")).StatusCode == HttpStatusCode.Forbidden, "server: tablet page needs its key");
        var page = await tablet.GetStringAsync("/t/?k=" + tkey);
        check(page.Contains("EventSource") && page.Contains("events?k="), "server: tablet page");
        using var ev = await tablet.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/t/events?k=" + tkey), HttpCompletionOption.ResponseHeadersRead);
        var reader = new StreamReader(await ev.Content.ReadAsStreamAsync(), Encoding.UTF8);
        async Task<string> Next()
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            while (true)
            {
                var line = await reader.ReadLineAsync(cts.Token);
                if (line == null) return "";
                if (line.StartsWith("data: ")) return line[6..];
            }
        }
        var first = await Next();
        check(first.Contains("\"qr\"") || first.Contains("\"idle\""), "server: tablet gets the current screen: " + first[..Math.Min(60, first.Length)]);
        var q2 = await (await cashier.PostAsJsonAsync("/api/qr", new Api.QrRequest(acc1, 3800m, "1S6900000", "1S6900000", "staff", "PC1", "0.3.0", bill))).Content.ReadFromJsonAsync<Api.QrResponse>(Web);
        var shown = await Next();
        check(shown.Contains("\"qr\"") && shown.Contains("3,800.00") && shown.Contains("สินค้าตัวอย่าง A"), "server: QR with the items pushed to the tablet");
        check(q2!.Tablets == 1, "server: one tablet connected");
        check(qr.Repeat == 1 && q2.Repeat == 2, "server: second QR of the same bill counted: " + qr.Repeat + "/" + q2.Repeat);
        var seenInfo = await cashier.GetFromJsonAsync<Api.InfoResponse>("/api/info?doc=1s6900000", Web);
        check(seenInfo!.Seen!.Count == 2 && seenInfo.Seen[0].Amount == 3800m && seenInfo.Seen[0].Where == "POS1", "server: QRs of a bill told before the next one");
        check((await cashier.GetFromJsonAsync<Api.InfoResponse>("/api/info?doc=OTHER", Web))!.Seen!.Count == 0, "server: a new bill has none");
        await cashier.PostAsync("/api/qr/" + q2.QrId + "/close", null);
        check((await Next()).Contains("\"thanks\""), "server: thank-you on close");
        check((await Next()).Contains("\"idle\""), "server: welcome screen after the thank-you");

        // ---- scan on the tablet only ----
        await admin.SendAsync(A(HttpMethod.Post, "/admin/api/devices/" + devId, new { name = "POS1", accountIds = new[] { acc1 }, defaultAccountId = acc1, tabletOnly = true }));
        var q3 = await (await cashier.PostAsJsonAsync("/api/qr", new Api.QrRequest(acc1, 50m, "1S6900001", "1S6900001", "staff", "PC1", "0.3.0", null))).Content.ReadFromJsonAsync<Api.QrResponse>(Web);
        check(q3!.Payload == null && q3.TabletOnly, "server: tablet-only PC gets no QR payload");
        check((await Next()).Contains(PromptPay.Payload("0812345678", 50m)), "server: …but its tablet does");

        // ---- the log ----
        var log = await Json(await admin.SendAsync(A(HttpMethod.Get, "/admin/api/log")));
        var rows = log!["rows"]!.AsArray();
        check(rows.Count(r => r!["type"]!.GetValue<string>() == "QR") == 3 && log["problems"]!.AsArray().Count == 0, "server: 3 QRs logged, chain intact");
        check(rows.Any(r => r!["detail"]!.GetValue<string>().StartsWith("จับคู่เครื่อง POS1")) && rows.Any(r => r!["detail"]!.GetValue<string>().StartsWith("เพิ่มบัญชี ร้านตัวอย่าง xxx-xxx-5678")), "server: changes logged in Thai");
        var csv = await (await admin.SendAsync(A(HttpMethod.Get, "/admin/api/log.csv"))).Content.ReadAsStringAsync();
        check(csv.Contains("1S6900001") && csv.Contains("3800.00"), "server: CSV");
        check(rows.Count(r => r!["detail"]!.GetValue<string>().Contains("QR ซ้ำบิลเดิม ครั้งที่ 2")) == 1, "server: the repeated QR marked in the log");
        check(File.Exists(ChainLog.MonthFile(Path.Combine(dir, "log.jsonl"), ChainLog.Month(DateTime.Now))), "server: log in this month's file");

        // ---- backup ----
        var bk = await Json(await admin.SendAsync(A(HttpMethod.Post, "/admin/api/backup")));
        var bkName = bk!["name"]!.GetValue<string>();
        check(Backup.ValidName(bkName) && File.Exists(Path.Combine(Backup.Dir(dir), bkName)), "server: backup made: " + bkName);
        var zipBytes = await (await admin.SendAsync(A(HttpMethod.Get, "/admin/api/backup/" + bkName))).Content.ReadAsByteArrayAsync();
        using (var z = new System.IO.Compression.ZipArchive(new MemoryStream(zipBytes)))
            check(z.GetEntry("data.json") != null && z.Entries.Any(e => e.Name.StartsWith("log-")), "server: the zip has data.json and the log");
        check((await admin.SendAsync(A(HttpMethod.Get, "/admin/api/backup/..%5Cdata.json"))).StatusCode == HttpStatusCode.NotFound, "server: only backup files can be downloaded");
        check((await admin.SendAsync(A(HttpMethod.Post, "/admin/api/settings", new { port, maxAmount = 200000, shopName = "", backupFolder = "relative\\x", checkUpdates = true }))).StatusCode == HttpStatusCode.BadRequest, "server: backup folder must be a full path");
        var dest = Path.Combine(Path.GetTempPath(), "ngk-dest-" + Guid.NewGuid().ToString("N"));
        var saved = await Json(await admin.SendAsync(A(HttpMethod.Post, "/admin/api/settings", new { port, maxAmount = 200000, shopName = "", backupFolder = dest, checkUpdates = false })));
        var exDir = Path.Combine(Path.GetTempPath(), "express-share");
        check((await admin.SendAsync(A(HttpMethod.Post, "/admin/api/settings", new { port, maxAmount = 200000, shopName = "", backupFolder = dest, checkUpdates = false, expressFolder = exDir, showItems = false }))).IsSuccessStatusCode, "server: Express folder set by the owner");
        var exInfo = await cashier.GetFromJsonAsync<Api.InfoResponse>("/api/info", Web);
        check(exInfo!.ExpressFolder == exDir && exInfo.ShowItems == false, "server: cashier PCs get the Express folder from the owner");
        check((await admin.SendAsync(A(HttpMethod.Post, "/admin/api/settings", new { port, maxAmount = 200000, shopName = "", backupFolder = dest, checkUpdates = false, expressFolder = "relative", showItems = true }))).StatusCode == HttpStatusCode.BadRequest, "server: Express folder must be a full path");
        check(saved!["copy"]!["ok"]!.GetValue<bool>() && File.Exists(Path.Combine(dest, bkName)), "server: backup copied to the owner's folder at once");
        var data2 = await Json(await admin.SendAsync(A(HttpMethod.Get, "/admin/api/data")));
        check(data2!["backup"]!["files"]!.AsArray().Count == 1 && data2["settings"]!["backupFolder"]!.GetValue<string>() == dest && data2["update"] == null, "server: backup shown on the admin page");
        var missingDrive = OperatingSystem.IsWindows() ? @"Q:\nothing" : "/proc/nothing/here";
        var st2 = new ServerStatus();
        // the tray icon: asks what to copy, tells how it went (this PC only, no PIN session)
        var plain = new HttpClient { BaseAddress = new Uri("http://localhost:" + port) };
        var task = await Json(await plain.GetAsync("/admin/tray/backup"));
        check(task!["dest"]!.GetValue<string>() == dest && !task["now"]!.GetValue<bool>(), "server: tray icon told where to copy");
        var trayNoHeader = await plain.PostAsJsonAsync("/admin/tray/backup", new { ok = true, message = "x" });
        check(trayNoHeader.StatusCode == HttpStatusCode.BadRequest, "server: tray report needs the header");
        var rep = new HttpRequestMessage(HttpMethod.Post, "/admin/tray/backup") { Content = JsonContent.Create(new { ok = true, message = "คัดลอกแล้ว" }) };
        rep.Headers.Add("X-NgernKao", "1");
        check((await plain.SendAsync(rep)).IsSuccessStatusCode, "server: tray reports the copy");
        var afterTray = await Json(await admin.SendAsync(A(HttpMethod.Get, "/admin/api/data")));
        check(afterTray!["backup"]!["copy"]!["message"]!.GetValue<string>().Contains("ไอคอนในถาด") && afterTray["backup"]!["tray"]!.GetValue<bool>(), "server: the tray's copy shown on the admin page");
        check(Backup.Probe(dest).Ok && !Directory.GetFiles(dest, ".ngernkao-test").Any(), "server: write test leaves nothing");
        check(Backup.IsShare(@"\\NAS\backup") && !Backup.IsShare(@"E:\backup"), "server: share or not");
        check(Backup.ProfileWarning(@"C:\Users\someone\OneDrive\Desktop\เงินเข้า") != null && Backup.ProfileWarning(@"c:\users\a\Documents") != null
            && Backup.ProfileWarning(@"E:\OneDrive\backup") != null, "server: a folder in a user's own folders is warned about");
        check(Backup.ProfileWarning(@"D:\NgernKaoBackup") == null && Backup.ProfileWarning(@"\\NAS\backup") == null && Backup.ProfileWarning("") == null,
            "server: other folders are not");
        var sync = Backup.Sync(Backup.Dir(dir), dest);
        check(sync == null, "server: nothing to copy when the folder has every backup");
        try { Directory.Delete(dest, true); } catch { }

        // ---- revoke ----
        await admin.SendAsync(A(HttpMethod.Post, "/admin/api/devices/" + devId + "/revoke"));
        check((await cashier.GetAsync("/api/info")).StatusCode == HttpStatusCode.Unauthorized, "server: revoked PC refused");
        check((await tablet.GetAsync("/t/?k=" + tkey)).StatusCode == HttpStatusCode.Forbidden, "server: its tablets stop too");

        // ---- restore the backup made before the PC was revoked ----
        HttpRequestMessage Restore(string pin)
        {
            var q = A(HttpMethod.Post, "/admin/api/restore");
            q.Content = new ByteArrayContent(zipBytes);
            q.Headers.Add("X-NgernKao-Pin", pin);
            q.Headers.Add("X-NgernKao-File", Uri.EscapeDataString(bkName));
            return q;
        }
        check((await admin.SendAsync(Restore("000000"))).StatusCode == HttpStatusCode.Forbidden, "server: restore needs the PIN");
        var junk = A(HttpMethod.Post, "/admin/api/restore");
        junk.Content = new ByteArrayContent(Encoding.UTF8.GetBytes("not a zip"));
        junk.Headers.Add("X-NgernKao-Pin", "246810");
        check((await admin.SendAsync(junk)).StatusCode == HttpStatusCode.BadRequest, "server: a file that is not a backup is refused");
        var restored = await admin.SendAsync(Restore("246810"));
        check(restored.IsSuccessStatusCode, "server: restored");
        var kept = (await Json(restored))!["kept"]!.GetValue<string>();
        check(kept.EndsWith("-beforerestore.zip") && File.Exists(Path.Combine(Backup.Dir(dir), kept)), "server: restore names the copy of what was there: " + kept);
        check((await cashier.GetAsync("/api/info")).IsSuccessStatusCode, "server: the PC paired in the backup works again");
        check(Backup.List(Backup.Dir(dir)).Any(f => f.Name.EndsWith("-beforerestore.zip")), "server: what was there kept before the restore");
        var log2 = await Json(await admin.SendAsync(A(HttpMethod.Get, "/admin/api/log")));
        check(log2!["problems"]!.AsArray().Count == 0 && log2["rows"]!.AsArray().Any(r => r!["detail"]!.GetValue<string>().Contains(bkName)), "server: restore logged, chain intact");
        check((await cashier.GetFromJsonAsync<Api.InfoResponse>("/api/info?doc=1S6900000", Web))!.Seen!.Count == 2, "server: repeat list follows the restored log");

        // the data survives a restart
        var store = new Store(dir);
        check(store.Read(d => d.Accounts.Count) == 2 && store.Read(d => d.Settings.AdminHash) != "", "server: data kept on disk");
    }
}
