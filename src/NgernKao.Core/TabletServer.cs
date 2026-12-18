using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NgernKao;

// What the tablet shows, as the JSON the page reads: the welcome screen, a
// QR with the bill's items, or the thank-you.
public static class TabletScreen
{
    static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Idle(string shop) => JsonSerializer.Serialize(new { kind = "idle", shop }, Json);

    public static string Thanks(string shop) => JsonSerializer.Serialize(new { kind = "thanks", shop }, Json);

    // svg: the QR drawn by the cashier PC (the tablet needs no QR library and
    // no internet). ttl: seconds before the tablet goes back to the welcome
    // screen by itself, if the cashier PC is switched off while a QR shows.
    public static string Qr(string title, string detail, decimal amount, string note, string svg, ExpressData.Bill? bill, int ttl = 900) =>
        JsonSerializer.Serialize(new
        {
            kind = "qr",
            title,
            detail,
            amount = Money.Baht(amount),
            note,
            svg,
            ttl,
            items = bill?.Lines.Select(l => new
            {
                name = l.Name + (l.Disc != "" ? " (ลด " + l.Disc + ")" : ""),
                qty = Money.Qty(l.Qty) + " " + l.Unit,
                price = Money.Baht(l.Price),
                amount = Money.Baht(l.Amount),
            }),
            docNo = bill?.DocNo ?? "",
            sums = bill == null ? null : Sums(bill),
            net = bill == null ? "" : Money.Baht(bill.Net),
        }, Json);

    static List<string[]> Sums(ExpressData.Bill b)
    {
        var s = new List<string[]>();
        if (b.Discount != 0 || b.Vat != 0) s.Add(["รวมเป็นเงิน", Money.Baht(b.Amount)]);
        if (b.Discount != 0) s.Add(["ส่วนลด", Money.Baht(-b.Discount)]);
        if (b.Vat != 0) s.Add(["ภาษีมูลค่าเพิ่ม", Money.Baht(b.Vat)]);
        return s;
    }
}

// The customer screen on a tablet (iPad / Android) on the shop's Wi-Fi: a
// small web server on the cashier PC. The tablet opens the page once in its
// browser (full screen from the home screen) and the PC pushes every change
// with Server-Sent Events, which every browser since iOS 5 understands.
// Nothing leaves the shop's network. The page and the events answer only to
// the access key in the link, so others on the Wi-Fi cannot watch.
// Plain sockets, not HttpListener: no URL reservation or admin rights needed.
public sealed class TabletServer : IDisposable
{
    sealed class Client(TcpClient tcp, Stream stream)
    {
        public readonly TcpClient Tcp = tcp;
        public readonly Stream Stream = stream;
        public readonly SemaphoreSlim Gate = new(1, 1);
    }

    readonly TcpListener listener;
    readonly string key;
    readonly CancellationTokenSource stop = new();
    readonly object gate = new();
    readonly List<Client> clients = [];
    string state;

    public int Port { get; }
    public int Clients { get { lock (gate) return clients.Count; } }

    public TabletServer(int port, string key, string initialState)
    {
        this.key = key;
        state = initialState;
        listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _ = AcceptLoop();
        _ = Heartbeat();
    }

    // A random access key for the link: letters and digits that read clearly.
    public static string NewKey()
    {
        const string chars = "abcdefghjkmnpqrstuvwxyz23456789";
        return new string(Enumerable.Range(0, 10).Select(_ => chars[RandomNumberGenerator.GetInt32(chars.Length)]).ToArray());
    }

    // The links a tablet on the same network can open, one per IPv4 address of this PC.
    public static List<string> Links(int port, string key, string path = "/")
    {
        var list = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var a in ni.GetIPProperties().UnicastAddresses)
                    if (a.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a.Address) && !a.Address.ToString().StartsWith("169.254."))
                        list.Add($"http://{a.Address}:{port}{path}?k={key}");
            }
        }
        catch { }
        return list.Distinct().ToList();
    }

    // Show this on every tablet now, and on any that connects later.
    public void Show(string json)
    {
        lock (gate) state = json;
        _ = Broadcast("data: " + json + "\n\n");
    }

    async Task AcceptLoop()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient tcp;
            try { tcp = await listener.AcceptTcpClientAsync(stop.Token); }
            catch { if (stop.IsCancellationRequested) return; await Task.Delay(200); continue; }
            _ = Handle(tcp);
        }
    }

    async Task Handle(TcpClient tcp)
    {
        bool keep = false;
        try
        {
            tcp.NoDelay = true;
            var stream = tcp.GetStream();
            var (method, target) = await ReadRequest(stream);
            if (method == "") return;
            var path = target;
            var query = "";
            int q = target.IndexOf('?');
            if (q >= 0) { path = target[..q]; query = target[(q + 1)..]; }
            if (method != "GET" && method != "HEAD") { await Reply(stream, "405 Method Not Allowed", "text/plain; charset=utf-8", "method not allowed"); return; }
            if (path == "/favicon.ico") { await Reply(stream, "404 Not Found", "text/plain; charset=utf-8", ""); return; }
            if (QueryValue(query, "k") != key)
            {
                await Reply(stream, "403 Forbidden", "text/html; charset=utf-8", TabletPage.Forbidden);
                return;
            }
            if (path == "/")
            {
                await Reply(stream, "200 OK", "text/html; charset=utf-8", TabletPage.Html);
                return;
            }
            if (path == "/events")
            {
                string now;
                lock (gate) now = state;
                var head = "HTTP/1.1 200 OK\r\nContent-Type: text/event-stream; charset=utf-8\r\nCache-Control: no-cache, no-store\r\nConnection: keep-alive\r\nX-Accel-Buffering: no\r\n\r\n";
                var first = Encoding.UTF8.GetBytes(head + "retry: 2000\n\ndata: " + now + "\n\n");
                await stream.WriteAsync(first, stop.Token);
                await stream.FlushAsync(stop.Token);
                lock (gate) clients.Add(new Client(tcp, stream));
                keep = true;
                return;
            }
            await Reply(stream, "404 Not Found", "text/plain; charset=utf-8", "not found");
        }
        catch { }
        finally
        {
            if (!keep) tcp.Dispose();
        }
    }

    // The request line, then the headers up to the empty line (8 KB at most, 10 s).
    static async Task<(string Method, string Target)> ReadRequest(Stream s)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var buf = new byte[8192];
        int n = 0;
        while (n < buf.Length)
        {
            int got = await s.ReadAsync(buf.AsMemory(n), cts.Token);
            if (got == 0) break;
            n += got;
            if (Encoding.ASCII.GetString(buf, 0, n).Contains("\r\n\r\n")) break;
        }
        var text = Encoding.ASCII.GetString(buf, 0, n);
        var line = text.Split("\r\n")[0].Split(' ');
        return line.Length >= 2 ? (line[0], line[1]) : ("", "");
    }

    static string QueryValue(string query, string name)
    {
        foreach (var part in query.Split('&'))
        {
            var kv = part.Split('=', 2);
            if (kv.Length == 2 && kv[0] == name) return Uri.UnescapeDataString(kv[1]);
        }
        return "";
    }

    static async Task Reply(Stream s, string status, string type, string body)
    {
        var b = Encoding.UTF8.GetBytes(body);
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {b.Length}\r\nCache-Control: no-cache, no-store\r\nConnection: close\r\n\r\n");
        await s.WriteAsync(head);
        await s.WriteAsync(b);
        await s.FlushAsync();
    }

    async Task Broadcast(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        Client[] now;
        lock (gate) now = clients.ToArray();
        foreach (var c in now) await Send(c, bytes);
    }

    async Task Send(Client c, byte[] bytes)
    {
        bool ok = false;
        if (await c.Gate.WaitAsync(TimeSpan.FromSeconds(5)))
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await c.Stream.WriteAsync(bytes, cts.Token);
                await c.Stream.FlushAsync(cts.Token);
                ok = true;
            }
            catch { }
            finally { c.Gate.Release(); }
        }
        if (!ok) Drop(c);
    }

    void Drop(Client c)
    {
        lock (gate) clients.Remove(c);
        try { c.Tcp.Dispose(); } catch { }
    }

    // A comment line every 15 s: finds tablets that went away, and keeps
    // Wi-Fi routers from closing a quiet connection.
    async Task Heartbeat()
    {
        var ping = Encoding.ASCII.GetBytes("event: ping\ndata: 1\n\n");
        while (!stop.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(15), stop.Token); } catch { return; }
            Client[] now;
            lock (gate) now = clients.ToArray();
            foreach (var c in now) await Send(c, ping);
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        try { listener.Stop(); } catch { }
        Client[] now;
        lock (gate) { now = clients.ToArray(); clients.Clear(); }
        foreach (var c in now) try { c.Tcp.Dispose(); } catch { }
    }
}
