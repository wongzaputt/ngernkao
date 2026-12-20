using System.Globalization;
using System.Net.Sockets;
using System.Text;
using NgernKao;

// Plain checks with no test packages, so they build anywhere with only the
// .NET SDK:  dotnet run --project tests/NgernKao.Tests
// Exit code 0 = all passed.
int failed = 0, passed = 0;
void Check(bool ok, string what)
{
    if (ok) passed++;
    else { failed++; Console.WriteLine("FAIL: " + what); }
}
void Equal<T>(T want, T got, string what) => Check(Equals(want, got), $"{what}\n  want {want}\n  got  {got}");

// ---- PromptPay ----
Equal((ushort)0x29B1, PromptPay.Crc16("123456789"), "CRC-16/CCITT-FALSE check value");
// Whole payloads, checked independently (Python binascii.crc_hqx(data, 0xFFFF)).
foreach (var (id, amount, want) in new[]
{
    ("081-234-5678", 0m, "00020101021129370016A0000006770101110113006681234567853037645802TH6304823E"),
    ("0812345678", 4.22m, "00020101021229370016A00000067701011101130066812345678530376454044.225802TH63042352"),
    ("0-1055-12399-99-1", 1234.5m, "00020101021229370016A00000067701011102130105512399991530376454071234.505802TH63047244"),
    ("123456789012345", 100m, "00020101021229390016A000000677010111031512345678901234553037645406100.005802TH63042028"),
    ("0812345678", 0.004m, "00020101021129370016A0000006770101110113006681234567853037645802TH6304823E"), // rounds to 0: no amount
})
    Equal(want, PromptPay.Payload(id, amount), $"Payload({id}, {amount})");

// The amount is always written with two decimals, whatever the culture.
var saved = CultureInfo.CurrentCulture;
CultureInfo.CurrentCulture = new CultureInfo("de-DE"); // decimal comma
Check(PromptPay.Payload("0812345678", 3300m).Contains("54073300.00"), "amount uses a dot in any culture");
CultureInfo.CurrentCulture = saved;

foreach (var bad in new[] { "", "12345", "1812345678", "08123456789", "0812a45678" })
    Check(!PromptPay.TryNormalize(bad, out _, out _, out _), $"PromptPay ID {bad} refused");
foreach (var bad in new[] { -1m, PromptPay.MaxAmount + 0.01m })
{
    bool threw = false;
    try { PromptPay.Payload("0812345678", bad); } catch (ArgumentOutOfRangeException) { threw = true; }
    Check(threw, $"amount {bad} refused");
}
Equal("xxx-xxx-5678", PromptPay.Mask("081-234-5678"), "Mask phone");
Equal("x-xxxx-xxxxx-99-1", PromptPay.Mask("0105512399991"), "Mask tax ID");

// ---- Money (as Express shows it) ----
foreach (var (text, want) in new[] { ("3,300.00", 3300m), ("3300.00", 3300m), ("0.50", 0.5m), ("1,234,567.8", 1234567.8m), (" 12 ", 12m) })
    Check(Money.TryParse(text, out var v) && v == want, $"Money.TryParse({text})");
foreach (var bad in new[] { "", "-5.00", "1.234", "12,34.00", "abc", "1 000.00", "๑๒๓" })
    Check(!Money.TryParse(bad, out _), $"Money.TryParse({bad}) refused");
Equal("3,300.00", Money.Baht(3300m), "Baht");

// ---- DBF + ExpressData on a made-up company folder ----
var dir = Path.Combine(Path.GetTempPath(), "ngernkao-test-" + Guid.NewGuid().ToString("N"), "COMPANY69");
Directory.CreateDirectory(dir);
try
{
    TestDbf.Write(Path.Combine(dir, "ARTRN.DBF"),
        [("DOCNUM", 'C', 12), ("AMOUNT", 'N', 14), ("DISCAMT", 'N', 14), ("AFTDISC", 'N', 14), ("VATAMT", 'B', 8), ("NETAMT", 'N', 14)],
        [
            (false, ["1S6900122", 500m, 0m, 500m, 0m, 500m]),
            (true, ["1S6900123", 1m, 0m, 1m, 0m, 1m]), // deleted: ignored
            (false, ["1S6900123", 3300m, 0m, 3300m, 0m, 3300m]),
        ]);
    TestDbf.Write(Path.Combine(dir, "STCRD.DBF"),
        [("DOCNUM", 'C', 12), ("SEQNUM", 'C', 3), ("STKDES", 'C', 40), ("TRNQTY", 'N', 14), ("TQUCOD", 'C', 2), ("UNITPR", 'N', 14), ("DISC", 'C', 10), ("TRNVAL", 'N', 14)],
        [
            (false, ["1S6900123", "2", "สินค้าทดสอบ (12x1ลิตร)", 1m, "01", 0m, "", 0m]),
            (false, ["1S6900123", "1", "สินค้าทดสอบ (12x1ลิตร)", 12m, "01", 100m, "", 1200m]),
            (false, ["1S6900122", "1", "อื่น", 1m, "01", 500m, "", 500m]),
            (false, ["1S6900123", "3", "สินค้าทดสอบ2 (6x4ลิตร)", 6m, "02", 350m, "", 2100m]),
            (true, ["1S6900123", "4", "ลบแล้ว", 1m, "02", 99m, "", 99m]),
        ]);
    TestDbf.Write(Path.Combine(dir, "ISTAB.DBF"),
        [("TABTYP", 'C', 2), ("TYPCOD", 'C', 2), ("SHORTNAM", 'C', 10), ("TYPDES", 'C', 30)],
        [(false, ["20", "01", "", "ขวด"]), (false, ["20", "02", "กล", "แกลลอน"]), (false, ["21", "01", "", "ไม่ใช่หน่วย"])]);

    var (bill, why) = ExpressData.Read(dir, "1S6900123", 3300m);
    Check(bill != null, "bill read: " + why);
    if (bill != null)
    {
        Equal(3, bill.Lines.Count, "lines (deleted one skipped)");
        Equal("สินค้าทดสอบ (12x1ลิตร)", bill.Lines[0].Name, "Thai name, in SEQNUM order");
        Equal(12m, bill.Lines[0].Qty, "qty");
        Equal("ขวด", bill.Lines[0].Unit, "unit name from ISTAB");
        Equal("แกลลอน", bill.Lines[2].Unit, "unit name from ISTAB (2)");
        Equal(3300m, bill.Net, "net");
        Equal("COMPANY69", bill.Folder, "folder");
    }
    var (b2, why2) = ExpressData.Read(dir, "1S6900123", 3299m);
    Check(b2 == null && why2.Contains("ไม่ตรงกับหน้าจอ"), "screen total must match: " + why2);
    // The folder above the company folders works too.
    var (b3, why3) = ExpressData.Read(Path.GetDirectoryName(dir)!, "1S6900123", 3300m);
    Check(b3 != null, "found from the folder above: " + why3);
    Check(ExpressData.LooksLikeData(dir) && ExpressData.LooksLikeData(Path.GetDirectoryName(dir)!), "LooksLikeData");
    Check(!ExpressData.LooksLikeData(Path.GetTempPath() + "no-such-folder"), "LooksLikeData (missing)");
    var (b4, why4) = ExpressData.Read(dir, "1S6900999", 1m);
    Check(b4 == null && why4.Contains("ไม่พบบิล"), "missing bill: " + why4);
}
finally
{
    try { Directory.Delete(Path.GetDirectoryName(dir)!, true); } catch { }
}

// ---- Printed slip ----
{
    var acc = new Account { Name = "ร้านตัวอย่าง", Detail = "ธนาคารตัวอย่าง 000-0-00000-0", PromptPayId = "0812345678" };
    var at = new DateTime(2026, 12, 16, 12, 0, 0);
    var sample = ExpressData.Sample() with { Date = new DateTime(2026, 12, 15) };
    var rows = Slip.Build(acc, 3800m, "1S6900000", sample, at, "ขอบคุณค่ะ");
    string All(List<SlipRow> r) => string.Join("\n", r.Select(x => x.Left + " | " + x.Right));
    var all = All(rows);
    foreach (var want in new[] { "เลขที่ 1S6900000 | วันที่ 15/12/2569", "1. สินค้าตัวอย่าง A (12x1ลิตร)", "12 ขวด x 100.00 | 1,200.00",
                                 "3 ถุง x 185.00 ลด 5% | 527.25", "ส่วนลด | -27.25", "ยอดรวม 4 รายการ | 3,800.00 บาท", "3,800.00 บาท",
                                 "อ้างอิง: 1S6900000", "16/12/2569 12:00", "ขอบคุณค่ะ" })
        Check(all.Contains(want), "slip has " + want + "\n" + all);
    Equal(1, rows.Count(r => r.Kind == SlipKind.Qr), "slip has one QR");
    var qrOnly = Slip.Build(acc, 1m, "", null, at);
    Check(!All(qrOnly).Contains("รายการ") && qrOnly.Any(r => r.Kind == SlipKind.Qr) && All(qrOnly).Contains("1.00 บาท"), "QR-only slip");
    Equal("1,250", Money.Qty(1250m), "Qty");
    Equal("2.5", Money.Qty(2.5m), "Qty decimal");
}

// ---- Tablet screen: JSON and the little web server ----
{
    var qrJson = TabletScreen.Qr("ร้าน <ตัวอย่าง>", "", 3800m, "1S6900000", "<svg></svg>", ExpressData.Sample());
    using (var doc = System.Text.Json.JsonDocument.Parse(qrJson))
    {
        var r = doc.RootElement;
        Equal("qr", r.GetProperty("kind").GetString(), "json kind");
        Equal("3,800.00", r.GetProperty("amount").GetString(), "json amount");
        Equal(4, r.GetProperty("items").GetArrayLength(), "json items");
        Equal("สินค้าตัวอย่าง C (1 กก.) (ลด 5%)", r.GetProperty("items")[3].GetProperty("name").GetString(), "json item name");
        Equal("ร้าน <ตัวอย่าง>", r.GetProperty("title").GetString(), "json title kept as text");
    }
    Check(!qrJson.Contains('\n'), "json is one line (one SSE data line)");
    Check(TabletScreen.Qr("a", "", 1m, "", "", null).Contains("\"items\":null"), "json without bill");

    var key = TabletServer.NewKey();
    Check(key.Length == 10 && key.All(char.IsLetterOrDigit), "key");
    using var server = new TabletServer(0, key, TabletScreen.Idle("ร้านตัวอย่าง"));
    async Task<string> Get(string target)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync("127.0.0.1", server.Port);
        var st = tcp.GetStream();
        await st.WriteAsync(Encoding.ASCII.GetBytes("GET " + target + " HTTP/1.1\r\nHost: x\r\n\r\n"));
        using var rd = new StreamReader(st, Encoding.UTF8);
        return await rd.ReadToEndAsync();
    }
    var noKey = await Get("/");
    Check(noKey.StartsWith("HTTP/1.1 403"), "page without key refused");
    var wrongKey = await Get("/events?k=nope");
    Check(wrongKey.StartsWith("HTTP/1.1 403"), "events with a wrong key refused");
    var page = await Get("/?k=" + key);
    Check(page.StartsWith("HTTP/1.1 200") && page.Contains("EventSource") && page.Contains("ยินดีต้อนรับ"), "page with key");

    // Events: the current screen first, then every Show.
    using var tcp2 = new TcpClient();
    await tcp2.ConnectAsync("127.0.0.1", server.Port);
    var s2 = tcp2.GetStream();
    await s2.WriteAsync(Encoding.ASCII.GetBytes("GET /events?k=" + key + " HTTP/1.1\r\nHost: x\r\n\r\n"));
    var reader = new StreamReader(s2, Encoding.UTF8);
    async Task<string> NextData()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (true)
        {
            var line = await reader.ReadLineAsync(cts.Token);
            if (line == null) return "";
            if (line.StartsWith("data: ")) return line[6..];
        }
    }
    var firstEvent = await NextData();
    Check(firstEvent.Contains("\"idle\"") && firstEvent.Contains("ร้านตัวอย่าง"), "first event is the current screen: " + firstEvent);
    for (int i = 0; i < 50 && server.Clients == 0; i++) await Task.Delay(20);
    Equal(1, server.Clients, "one tablet connected");
    server.Show(qrJson);
    var second = await NextData();
    Equal(qrJson, second, "QR pushed to the tablet");
    server.Show(TabletScreen.Thanks("ร้านตัวอย่าง"));
    Check((await NextData()).Contains("\"thanks\""), "thank-you pushed");
    tcp2.Dispose();
    server.Show(TabletScreen.Idle("x")); // a closed tablet is dropped on the next send
    for (int i = 0; i < 100 && server.Clients > 0; i++) { await Task.Delay(30); server.Show(TabletScreen.Idle("x")); }
    Equal(0, server.Clients, "closed tablet dropped");
}

// ---- PIN lock, signed accounts, fingerprint ----
PinLock.Iterations = 2000; // fast checks; the program keeps its slow default
{
    var (lockData, code, key) = PinLock.Create("123456");
    Check(PinLock.Unlock(lockData, "123456") != null, "PIN opens the key");
    Check(PinLock.Unlock(lockData, "654321") == null, "wrong PIN does not");
    Check(PinLock.Unlock(lockData, "12345") == null && !PinLock.ValidPin("12a456") && !PinLock.ValidPin("1234567"), "PIN is 6 digits");
    Check(PinLock.UnlockWithRecovery(lockData, code.ToLowerInvariant().Replace("-", " ")) != null, "recovery code opens the key (any case, spaces)");
    Check(PinLock.UnlockWithRecovery(lockData, "AAAAA-AAAAA-AAAAA-AAAAA") == null, "wrong recovery code does not");
    var moved = PinLock.ChangePin(lockData, key, "000111");
    Check(PinLock.Unlock(moved, "000111") != null && PinLock.Unlock(moved, "123456") == null, "PIN changed");
    Check(PinLock.UnlockWithRecovery(moved, code) != null && moved.PublicKey == lockData.PublicKey, "same key and recovery code after a PIN change");

    var accounts = new List<Account> { new() { Name = "ร้านตัวอย่าง", PromptPayId = "0812345678" } };
    var signed = SignedAccounts.Make(accounts, key);
    Check(signed.IsValid(lockData), "signed accounts check");
    var json = System.Text.Json.JsonSerializer.Serialize(signed);
    var tampered = System.Text.Json.JsonSerializer.Deserialize<SignedAccounts>(json.Replace("0812345678", "0899999999"))!;
    Check(!tampered.IsValid(lockData), "an account changed without the PIN is refused");
    var (other, _, otherKey) = PinLock.Create("999999");
    Check(!SignedAccounts.Make(accounts, otherKey).IsValid(lockData), "signed with another PIN's key is refused");
    var fp = SignedAccounts.Fingerprint(lockData, accounts);
    Check(fp.Length == 4 && fp == SignedAccounts.Fingerprint(lockData, accounts), "fingerprint stable");
    Check(fp != SignedAccounts.Fingerprint(other, accounts) || fp != SignedAccounts.Fingerprint(lockData, tampered.Accounts), "fingerprint changes with key or accounts");

    // ---- sealed, chained log ----
    var logDir = Path.Combine(Path.GetTempPath(), "ngk-log-" + Guid.NewGuid().ToString("N"));
    var logPath = Path.Combine(logDir, "qr.jsonl");
    using var pub = PinLock.Public(lockData);
    var log = new ChainLog(logPath, pub) { Clock = () => new DateTime(2026, 12, 5) };
    var logFile = ChainLog.MonthFile(logPath, "2026-12");
    for (int i = 1; i <= 5; i++) log.Append(new { type = "qr", doc = "1S69000" + i, amount = 100m * i });
    var closed = ChainLog.Read(logPath);
    Check(closed.Entries.Count == 5 && closed.Sealed == 5 && closed.Problems.Count == 0, "sealed log: chain checked without the PIN");
    Check(File.Exists(logFile) && !File.Exists(logPath), "the log goes to the month's file");
    Check(!File.ReadAllText(logFile).Contains("1S690001"), "sealed log: bill numbers not readable in the file");
    var open = ChainLog.Read(logPath, key);
    Check(open.Problems.Count == 0 && open.Entries[2].Data!["doc"]!.GetValue<string>() == "1S690003", "sealed log opened with the key");
    var lines = File.ReadAllLines(logFile).ToList();
    lines.RemoveAt(2);
    File.WriteAllLines(logFile, lines);
    var cut = ChainLog.Read(logPath, key);
    Check(cut.Problems.Any(p => p.Contains("หายไป")), "a line taken out shows: " + string.Join(" / ", cut.Problems));
    lines = File.ReadAllLines(logFile).ToList();
    var forged = new ChainLog(Path.Combine(logDir, "other.jsonl"), pub);
    forged.Append(new { type = "qr", doc = "FAKE", amount = 1m });
    lines[1] = File.ReadAllLines(ChainLog.Files(forged.Path)[0].File)[0];
    File.WriteAllLines(logFile, lines);
    var changed = ChainLog.Read(logPath, key);
    Check(changed.Problems.Count > 0, "a line replaced shows: " + string.Join(" / ", changed.Problems));
    var plainLog = new ChainLog(Path.Combine(logDir, "plain.jsonl"));
    plainLog.Append(new { a = 1 }); plainLog.Append(new { a = 2 });
    var plain = ChainLog.Read(plainLog.Path);
    Check(plain.Entries.Count == 2 && plain.Problems.Count == 0 && plain.Entries[1].Data!["a"]!.GetValue<int>() == 2, "plain chained log");
    // Two writers at once keep one unbroken chain.
    var par = Path.Combine(logDir, "par.jsonl");
    Parallel.For(0, 40, i => new ChainLog(par).Append(new { i }));
    var pr = ChainLog.Read(par);
    Check(pr.Entries.Count == 40 && pr.Problems.Count == 0, "parallel appends: " + pr.Entries.Count + " " + string.Join(" / ", pr.Problems));
    // One file a month; the chain goes on across the files, after the single file of before 0.5.
    var when = new DateTime(2026, 10, 30);
    var mPath = Path.Combine(logDir, "m.jsonl");
    var m = new ChainLog(mPath) { Clock = () => when };
    m.Append(new { n = 1 }); m.Append(new { n = 2 });
    File.Move(ChainLog.MonthFile(mPath, "2026-10"), mPath); // as a log from before 0.5
    when = new DateTime(2026, 11, 2);
    for (int i = 3; i <= 5; i++) m.Append(new { n = i });
    when = new DateTime(2026, 12, 1);
    m.Append(new { n = 6 }); m.Append(new { n = 7 });
    var mf = ChainLog.Files(mPath);
    Equal("|2026-11|2026-12", string.Join("|", mf.Select(f => f.Month)), "monthly files, the old one first");
    var mall = ChainLog.Read(mPath);
    Check(mall.Entries.Count == 7 && mall.Problems.Count == 0 && mall.Entries[6].Seq == 7, "chain across files: " + string.Join(" / ", mall.Problems));
    var dec = ChainLog.Read(mPath, null, "2026-12", "2026-12");
    Check(dec.Entries.Count == 2 && dec.Entries[0].Seq == 6 && dec.Problems.Count == 0, "one month read on its own: " + string.Join(" / ", dec.Problems));
    var nov = ChainLog.Read(mPath, null, "2026-11", "2026-11");
    Check(nov.Entries.Count == 3 && nov.Problems.Count == 0, "a middle month on its own");
    when = new DateTime(2026, 9, 1); // the clock went back: still after the last entry
    m.Append(new { n = 8 });
    Check(File.ReadAllLines(mf[2].File).Length == 3 && ChainLog.Read(mPath).Problems.Count == 0, "clock back: appended to the latest month");
    var novLines = File.ReadAllLines(mf[1].File).ToList();
    novLines.RemoveAt(novLines.Count - 1);
    File.WriteAllLines(mf[1].File, novLines);
    Check(ChainLog.Read(mPath).Problems.Any(p => p.Contains("หายไป")), "the last line of a month taken out shows");
    Check(ChainLog.Read(mPath, null, "2026-12").Problems.Count > 0, "and shows when only the next month is read");
    try { Directory.Delete(logDir, true); } catch { }
}

// ---- tablet links: the shop network before Tailscale / VPN ----
{
    static System.Net.IPAddress ip(string s) => System.Net.IPAddress.Parse(s);
    var ordered = TabletServer.Order([(ip("100.101.5.7"), "Tailscale"), (ip("172.20.1.4"), "vEthernet"), (ip("192.168.1.25"), "Wi-Fi"), (ip("8.8.8.8"), "x"), (ip("10.0.0.9"), "LAN2")]);
    Equal("192.168.1.25", ordered[1].Address.ToString(), "shop network kept in Windows' order");
    Check(ordered.Take(3).All(x => TabletServer.Rank(x.Address) == 0) && ordered[3].Network == "Tailscale" && ordered[4].Network == "x", "LAN first, then Tailscale, then others: " + string.Join(", ", ordered.Select(x => x.Address)));
    Check(TabletServer.Rank(ip("172.32.0.1")) == 2 && TabletServer.Rank(ip("100.63.0.1")) == 2 && TabletServer.Rank(ip("100.127.255.1")) == 1, "address ranges");
}

// ---- shop QR (bill payment, tag 30) ----
{
    static string Tlv(string t, string v) => t + v.Length.ToString("00") + v;
    var body = Tlv("00", "01") + Tlv("01", "11") + Tlv("30", Tlv("00", ShopQr.AidBill) + Tlv("01", "099999999999901") + Tlv("02", "000000001234567") + Tlv("03", "REF2TEST0001")) +
               Tlv("53", "764") + Tlv("58", "TH") + Tlv("59", "SAMPLE SHOP") + "6304";
    var tpl = body + PromptPay.Crc16(body).ToString("X4");
    var q = ShopQr.Parse(tpl, out var why);
    Check(q != null && q.IsBill && q.Biller == "099999999999901" && q.Ref1 == "000000001234567" && q.Ref2 == "REF2TEST0001", "shop QR read: " + why);
    var pay = q!.Payload(1250.5m);
    Check(pay.Contains("5303764" + "54071250.50" + "5802TH"), "amount placed in tag order: " + pay);
    Check(pay.EndsWith(PromptPay.Crc16(pay[..^4]).ToString("X4")) && ShopQr.Parse(pay, out _) != null, "new CRC");
    Check(pay.Replace("54071250.50", "") [..^8] == tpl[..^8], "every other field kept");
    var with5 = ShopQr.Parse(q.Payload(5m), out _)!.Payload(7m);
    Check(with5.Contains("54047.00") && !with5.Contains("54045.00"), "an amount already in the QR is replaced");
    Check(ShopQr.Parse(tpl[..^1] + (tpl[^1] == '0' ? '1' : '0'), out var crcWhy) == null && crcWhy.Contains("CRC"), "wrong CRC refused");
    Check(ShopQr.Parse("000201010211" + "5303840" + "6304", out _) == null, "too short / not a payment refused");
    Check(Payee.TryNormalize("  " + tpl + "\n", out var stored, out _) && stored == tpl, "payee: shop QR kept as text");
    Check(Payee.TryNormalize("081-234-5678", out var digits, out _) && digits == "0812345678", "payee: PromptPay as before");
    Equal("QR ร้านค้า ···0001", Payee.Label(tpl), "shop QR label");
    Equal(pay, Payee.Payload(tpl, 1250.5m), "payee payload");
    var acct = new Account { Name = "x", PromptPayId = tpl };
    Check(acct.PayTo.StartsWith("QR ร้านค้า") && new Account { Mask = "QR ร้านค้า ···4567" }.PayTo == "QR ร้านค้า ···4567" && new Account { Mask = "08x-xxx-5678" }.PayTo == "พร้อมเพย์ 08x-xxx-5678", "labels on cashier PCs");
    // a shop QR with a PromptPay ID inside (tag 29)
    var b29 = Tlv("00", "01") + Tlv("01", "11") + Tlv("29", Tlv("00", ShopQr.AidPromptPay) + Tlv("01", "0066812345678")) + Tlv("53", "764") + Tlv("58", "TH") + "6304";
    var t29 = b29 + PromptPay.Crc16(b29).ToString("X4");
    Check(ShopQr.Parse(t29, out _) is { Kind: "promptpay", Id: "0066812345678" }, "shop QR with PromptPay inside");
    Check(Payee.Payload(t29, 10m).Contains("540510.00") && ShopQr.Parse(Payee.Payload(t29, 10m), out _) != null, "tag 29 shop QR gets the amount");
    ShopQrSample.Text = tpl;
}

// ---- Buddhist-year dates ----
{
    var d20 = new DateTime(2026, 12, 20);
    foreach (var t in new[] { "20122569", "20122026", "20/12/2569", "20-12-2026", "20.12.2569", " 20/12/2026 ", "20/12" })
        Check(ThaiDates.Parse(t, new DateTime(2026, 1, 5)) == d20, "date typed as " + t);
    Check(ThaiDates.Parse("2/3/2570") == new DateTime(2027, 3, 2), "one-digit day and month");
    foreach (var t in new[] { "", "31022569", "32/12/2569", "20/13/2569", "2012", "20122", "abc", "20/12/1990" })
        Check(ThaiDates.Parse(t) == null, "not a date: " + t);
    Equal("20/12/2569", ThaiDates.Show(d20), "shown in พ.ศ.");
    Equal("2569-12-20 08:45:00", ThaiDates.Stamp("2026-12-20 08:45:00"), "log time in พ.ศ.");
    Equal("2569-12-20 08:45:00", ThaiDates.Stamp("2569-12-20 08:45:00"), "already พ.ศ.: as it is");
    Equal("", ThaiDates.Stamp(""), "no time");
}

// ---- new release ----
Check(UpdateCheck.IsNewer("0.5.0", "0.4.1") && UpdateCheck.IsNewer("v0.10.0", "0.9.9") && !UpdateCheck.IsNewer("0.4.1", "0.4.1") && !UpdateCheck.IsNewer("0.4.0", "0.4.1"), "version compare");
Check(!UpdateCheck.IsNewer("abc", "0.4.1") && UpdateCheck.IsNewer("0.5.0", "0.4.1+abc123"), "version compare: odd versions");

// ---- QRs of the same bill ----
{
    var rx = new RepeatIndex();
    Equal(1, rx.Add("1s690001 ", DateTime.Now.AddMinutes(-5), 100m, "POS1"), "first QR of a bill");
    Equal(2, rx.Add("1S690001", DateTime.Now, 120m, "POS2"), "second QR of the same bill");
    Equal(0, rx.Add("", DateTime.Now, 1m, ""), "no bill number: not counted");
    var w = RepeatIndex.Warning("1S690001", rx.Of("1S690001"));
    Check(w.Contains("2 ครั้ง") && w.Contains("120.00") && w.Contains("POS2"), "repeat warning: " + w);
    var rf = Path.Combine(Path.GetTempPath(), "ngk-rep-" + Guid.NewGuid().ToString("N") + ".json");
    rx.Add("OLD1", DateTime.Now.AddDays(-RepeatIndex.KeepDays - 1), 5m, "");
    rx.Save(rf);
    var back = RepeatIndex.Load(rf);
    Check(back.Of("1S690001").Count == 2 && back.Of("OLD1").Count == 0, "repeat list saved; older than 62 days forgotten");
    File.Delete(rf);
}

await ServerTests.Run(Check);
Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;

// Writes a small dBASE III table: C (text, code page 874), N (number) and B (double) fields.
static class TestDbf
{
    public static void Write(string path, (string Name, char Type, int Len)[] fields, (bool Deleted, object[] Values)[] rows)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var thai = Encoding.GetEncoding(874);
        int recLen = 1 + fields.Sum(f => f.Len), headerLen = 32 + 32 * fields.Length + 1;
        using var w = new BinaryWriter(File.Create(path));
        w.Write((byte)0x03); w.Write((byte)126); w.Write((byte)12); w.Write((byte)18);
        w.Write(rows.Length); w.Write((ushort)headerLen); w.Write((ushort)recLen);
        w.Write(new byte[20]);
        foreach (var f in fields)
        {
            var name = new byte[11];
            Encoding.ASCII.GetBytes(f.Name).CopyTo(name, 0);
            w.Write(name); w.Write((byte)f.Type); w.Write(new byte[4]); w.Write((byte)f.Len); w.Write((byte)(f.Type == 'N' ? 4 : 0)); w.Write(new byte[14]);
        }
        w.Write((byte)0x0D);
        foreach (var (deleted, values) in rows)
        {
            w.Write((byte)(deleted ? '*' : ' '));
            for (int i = 0; i < fields.Length; i++)
            {
                var f = fields[i];
                byte[] b = f.Type switch
                {
                    'B' => BitConverter.GetBytes((double)(decimal)values[i]),
                    'N' => Encoding.ASCII.GetBytes(((decimal)values[i]).ToString("0.0000", CultureInfo.InvariantCulture).PadLeft(f.Len)),
                    _ => thai.GetBytes(((string)values[i]).PadRight(f.Len)),
                };
                var cell = new byte[f.Len];
                Array.Copy(b, cell, Math.Min(b.Length, f.Len));
                w.Write(cell);
            }
        }
        w.Write((byte)0x1A);
    }
}

static class ShopQrSample { public static string Text = ""; }
