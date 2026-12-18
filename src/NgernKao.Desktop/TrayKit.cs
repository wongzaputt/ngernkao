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

// Ctrl+Alt+Q from anywhere in Windows.
public sealed class HotkeyWindow : NativeWindow, IDisposable
{
    const int WM_HOTKEY = 0x0312, Id = 1;
    const uint ModAlt = 0x1, ModControl = 0x2, ModNoRepeat = 0x4000;
    readonly Action onHotkey;

    public bool Registered { get; }

    public HotkeyWindow(Action onHotkey)
    {
        this.onHotkey = onHotkey;
        CreateHandle(new CreateParams());
        Registered = Native.RegisterHotKey(Handle, Id, ModControl | ModAlt | ModNoRepeat, (uint)Keys.Q);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY) onHotkey();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        Native.UnregisterHotKey(Handle, Id);
        DestroyHandle();
    }
}
