using System.Drawing.Drawing2D;

namespace NgernKao;

// Pieces every tray program has: the icon, the global hotkey, and the
// --probe / --preview commands for checking a cashier PC.
public static class TrayKit
{
    // A small round "฿" icon in the program's colour, drawn so no image file is needed.
    public static Icon MakeIcon(Color color, string mark = "฿")
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bg = new SolidBrush(color);
            g.FillEllipse(bg, 0, 0, 31, 31);
            using var f = new Font("Segoe UI", mark.Length > 1 ? 13 : 20, FontStyle.Bold, GraphicsUnit.Pixel);
            TextRenderer.DrawText(g, mark, f, new Rectangle(0, 0, 32, 32), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    // --probe <file>: what would be read from Express, for finding problems.
    public static void Probe(string file, string expressFolder)
    {
        var r = ExpressReader.Read();
        var text = $"{AppInfo.Title}\nok={r.Ok}\ndetail={r.Detail}\nkind={r.Kind}\nscreen={r.Screen}\namount={r.Amount}\nraw={r.Raw}\ndoc={r.DocNo}\ncustomer={r.Customer}\nmessage={r.Message}\n";
        if (r.Ok && r.Kind == "sale")
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var (bill, why) = ExpressData.Read(expressFolder, r.DocNo, r.Amount);
            text += $"items_ms={sw.ElapsedMilliseconds}\nitems_why={why}\n";
            if (bill != null)
            {
                text += $"items_folder={bill.Folder}\nitems_amount={bill.Amount}\nitems_discount={bill.Discount}\nitems_vat={bill.Vat}\nitems_net={bill.Net}\n";
                foreach (var l in bill.Lines) text += $"item={l.Name} | {l.Qty} {l.Unit} | {l.Price} | {l.Disc} | {l.Amount}\n";
            }
        }
        text += "\n---- windows ----\n" + ExpressReader.Diagnose();
        File.WriteAllText(file, text);
    }

    // --preview [bill no.]: a sample of the customer screen (not a payment QR)
    // on the extra screen, or the main screen when there is none.
    public static void Preview(string[] args, string expressFolder)
    {
        var sc = CustomerScreen.Find(new LocalSettings { CustomerScreen = true }) ?? Screen.PrimaryScreen!;
        var bill = ExpressData.Sample();
        if (args.Length == 2)
        {
            var (b, why) = ExpressData.Read(expressFolder, args[1].Trim().ToUpperInvariant(), null);
            if (b == null) { Ui.Message(why); return; }
            bill = b;
        }
        var v = CustomerView.Sample(sc, bill);
        var t = new System.Windows.Forms.Timer { Interval = args.Length == 2 ? 60000 : 8000 }; // a real bill: time to watch it scroll
        t.Tick += (_, _) => v.Close();
        t.Start();
        v.Click += (_, _) => v.Close();
        Application.Run(v);
    }

    // Reads the bill's items for the customer screens and the slip, at most
    // 3 s; returns them with why there are none.
    public static async Task<(ExpressData.Bill? Bill, string Why)> Items(Task<(ExpressData.Bill? Bill, string Why)>? items, ExpressRead read)
    {
        if (items == null) return (null, "");
        ExpressData.Bill? bill = null;
        string why;
        if (await Task.WhenAny(items, Task.Delay(3000)) == items) (bill, why) = items.Result;
        else why = "อ่านข้อมูล Express นานเกินไป";
        if (bill != null && (bill.DocNo != read.DocNo || bill.Net != read.Amount)) (bill, why) = (null, "รายการไม่ตรงกับบิลบนจอ");
        return (bill, why);
    }
}

// The hotkey that makes a QR, from anywhere in Windows: Ctrl+Alt+Q unless
// the settings say another (another program may use Ctrl+Alt+Q already).
public sealed class HotkeyWindow : NativeWindow, IDisposable
{
    const int WM_HOTKEY = 0x0312, Id = 1;
    const uint ModAlt = 0x1, ModControl = 0x2, ModShift = 0x4, ModNoRepeat = 0x4000;
    public const string Default = "Ctrl+Alt+Q";
    // Never a key alone or with Shift only: Express uses the F keys and the cashier types.
    public static readonly string[] Choices =
        ["Ctrl+Alt+Q", "Ctrl+Alt+W", "Ctrl+Alt+E", "Ctrl+Alt+R", "Ctrl+Alt+P", "Ctrl+Alt+Z", "Ctrl+Shift+Q",
         "Ctrl+Alt+F9", "Ctrl+Alt+F10", "Ctrl+Alt+F11", "Ctrl+Alt+F12"];
    readonly Action onHotkey;

    public bool Registered { get; private set; }
    public string Combo { get; private set; } = "";

    public HotkeyWindow(Action onHotkey, string combo = Default)
    {
        this.onHotkey = onHotkey;
        CreateHandle(new CreateParams());
        Set(combo);
    }

    // Changes the hotkey; false = another program has it.
    public bool Set(string combo)
    {
        if (!TryParse(combo, out _, out _)) combo = Default;
        if (Registered && combo == Combo) return true;
        if (Registered) Native.UnregisterHotKey(Handle, Id);
        TryParse(combo, out var mods, out var key);
        Combo = combo;
        Registered = Native.RegisterHotKey(Handle, Id, mods | ModNoRepeat, (uint)key);
        return Registered;
    }

    public static bool TryParse(string? combo, out uint mods, out Keys key)
    {
        mods = 0;
        key = Keys.None;
        if (string.IsNullOrWhiteSpace(combo)) return false;
        var parts = combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (var p in parts[..^1])
        {
            switch (p.ToLowerInvariant())
            {
                case "ctrl": mods |= ModControl; break;
                case "alt": mods |= ModAlt; break;
                case "shift": mods |= ModShift; break;
                default: return false;
            }
        }
        return (mods & ModControl) != 0 && (mods & (ModAlt | ModShift)) != 0 &&
               Enum.TryParse(parts[^1], true, out key) && key is >= Keys.A and <= Keys.Z or >= Keys.F1 and <= Keys.F12;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY) onHotkey();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Registered) Native.UnregisterHotKey(Handle, Id);
        DestroyHandle();
    }
}

// A new release on GitHub: a line at the top of the tray menu, and one
// balloon per version. Looked for a minute after start, then every few
// hours (GitHub is asked at most once in 20 hours; update.json keeps it).
public sealed class UpdateNotifier : IDisposable
{
    const string BalloonTitle = "เงินเข้า — มีรุ่นใหม่";
    readonly NotifyIcon tray;
    readonly Func<bool> enabled;
    readonly ToolStripMenuItem item;
    readonly System.Windows.Forms.Timer timer;
    UpdateCheck.Release? found;

    sealed class State
    {
        public DateTime Checked { get; set; }
        public string Latest { get; set; } = "";
        public string Url { get; set; } = "";
        public string Notified { get; set; } = "";
    }

    static string FilePath => Path.Combine(AppInfo.DataDir, "update.json");

    public UpdateNotifier(NotifyIcon tray, Func<bool> enabled)
    {
        this.tray = tray;
        this.enabled = enabled;
        item = new ToolStripMenuItem { Visible = false, Font = new Font(SystemFonts.MenuFont ?? Control.DefaultFont, FontStyle.Bold) };
        item.Click += (_, _) => Open();
        tray.ContextMenuStrip?.Items.Insert(0, item);
        tray.BalloonTipClicked += (_, _) => { if (tray.BalloonTipTitle == BalloonTitle) Open(); };
        timer = new System.Windows.Forms.Timer { Interval = 60_000 };
        timer.Tick += async (_, _) => { timer.Interval = 4 * 3600_000; await Check(); };
        timer.Start();
    }

    void Open()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(found?.Url ?? UpdateCheck.ReleasesPage) { UseShellExecute = true })?.Dispose(); }
        catch { }
    }

    async Task Check()
    {
        if (!enabled()) { item.Visible = false; return; }
        State st;
        try { st = File.Exists(FilePath) ? System.Text.Json.JsonSerializer.Deserialize<State>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch { st = new(); }
        if (DateTime.Now - st.Checked > TimeSpan.FromHours(20) || st.Latest == "")
        {
            var r = await UpdateCheck.Latest();
            if (r == null) return; // offline: next time
            st.Checked = DateTime.Now;
            st.Latest = r.Version;
            st.Url = r.Url;
        }
        if (!UpdateCheck.IsNewer(st.Latest, AppInfo.Version)) { item.Visible = false; Save(st); return; }
        found = new(st.Latest, st.Url);
        item.Text = "⬆ มีรุ่นใหม่ " + st.Latest + " — เปิดหน้าดาวน์โหลด";
        item.Visible = true;
        if (st.Notified != st.Latest)
        {
            tray.ShowBalloonTip(15000, BalloonTitle, UpdateCheck.Notice(found) + " (คลิกที่นี่)", ToolTipIcon.Info);
            st.Notified = st.Latest;
            Log.Write("new release " + st.Latest);
        }
        Save(st);
    }

    static void Save(State st)
    {
        try
        {
            Directory.CreateDirectory(AppInfo.DataDir);
            File.WriteAllText(FilePath, System.Text.Json.JsonSerializer.Serialize(st));
        }
        catch { }
    }

    public void Dispose()
    {
        timer.Stop();
        timer.Dispose();
    }
}
