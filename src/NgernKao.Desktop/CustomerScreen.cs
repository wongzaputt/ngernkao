using QRCoder;

namespace NgernKao;

// The extra screen facing the customer (จอเสริม, Windows set to Extend).
// Screens are looked up again at every QR, so a screen plugged in or out
// during the day needs no restart. Never by position in Screen.AllScreens:
// that order changes when a screen is re-plugged.
public static class CustomerScreen
{
    // The screen for the customer, or null to show the QR on the cashier's
    // screen only: turned off, one screen, or Duplicate mode.
    // The chosen screen may be Windows' main screen: some shops set the
    // customer's screen as main by mistake (often with DisplayPort).
    // Automatic, or the chosen one not plugged in: a screen Express is not on,
    // so a swapped main screen still sends the QR to the customer.
    public static Screen? Find(LocalSettings cfg, IntPtr express = default)
    {
        if (!cfg.CustomerScreen) return null;
        var all = All();
        if (all.Count < 2) return null;
        if (all.Find(s => s.DeviceName == cfg.CustomerScreenId) is { } chosen) return chosen;
        var cashier = express != IntPtr.Zero ? Screen.FromHandle(express).DeviceName : null;
        return all.Where(s => s.DeviceName != cashier).OrderBy(s => s.Primary).First();
    }

    // Every screen, the extra ones first.
    public static List<Screen> All() => Screen.AllScreens.OrderBy(s => s.Primary).ToList();

    public static string Describe(Screen s) =>
        s.DeviceName.Replace(@"\\.\", "") + " · " + s.Bounds.Width + "×" + s.Bounds.Height + (s.Primary ? " (จอหลัก)" : "");
}

// A full-screen window on the customer's screen: no border, no buttons, never
// takes the keyboard from the cashier. Painted in the screen's own pixels so a
// screen with another Windows scale still fits exactly, and every square of
// the QR is the same whole number of pixels, so it stays sharp on a small screen.
public sealed class CustomerView : Form
{
    public sealed record Line(string Text, float Size, bool Bold = false, Color? Color = null);

    readonly bool[,]? modules; // the QR with its quiet zone; true = dark
    readonly List<Line> above, below;
    readonly ExpressData.Bill? bill; // the items, shown beside the QR

    // Items that do not fit scroll by themselves (the screen has no touch):
    // a pause at the top, slowly down, a pause at the bottom, back up.
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer? ticker;
    Rectangle scrollArea; // the rows and the scroll bar, repainted on each tick
    int scrollMax;        // pixels the rows can move; 0 = all fit
    int scrollRow = 1, drawnOff = -1;
    Bitmap? rows;         // all item rows, drawn once
    const double HoldTop = 4, HoldBottom = 4, RowsPerSecond = 0.8, UpFaster = 3;

    public CustomerView(Screen screen, string? qrPayload, List<Line> above, List<Line> below, ExpressData.Bill? bill = null)
    {
        this.bill = bill;
        if (bill != null)
        {
            ticker = new System.Windows.Forms.Timer { Interval = 20 };
            // Repaint only when the rows move by a pixel (nothing during the pauses).
            ticker.Tick += (_, _) =>
            {
                if (scrollMax > 0 && (int)Math.Round(scrollMax * ScrollPosition(scrollMax, scrollRow)) != drawnOff)
                    Invalidate(scrollArea);
            };
            ticker.Start();
            FormClosed += (_, _) => { ticker.Dispose(); rows?.Dispose(); };
        }
        if (qrPayload != null)
        {
            using var gen = new QRCodeGenerator();
            using var data = gen.CreateQrCode(qrPayload, QRCodeGenerator.ECCLevel.M);
            int n = data.ModuleMatrix.Count;
            modules = new bool[n, n];
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                    modules[r, c] = data.ModuleMatrix[r][c];
        }
        this.above = above;
        this.below = below;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.White;
        DoubleBuffered = true;
        Bounds = screen.Bounds;
        Shown += (_, _) => Bounds = screen.Bounds;
        DpiChanged += (_, _) => Bounds = screen.Bounds;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            return cp;
        }
    }

    // Sizes are fractions of the screen height (Size 0.05 = 5 %). With a bill
    // on a landscape screen: items on the left, the QR on the right.
    protected override void OnPaint(PaintEventArgs e) => PaintTo(e.Graphics, ClientSize.Width, ClientSize.Height, e.ClipRectangle);

    public void PaintTo(Graphics g, int w, int h, Rectangle? clip = null)
    {
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        if (bill != null && w > h)
        {
            int split = (int)(w * 0.58f);
            DrawBill(g, new Rectangle(0, 0, split, h), h);
            using var pen = new Pen(Color.Gainsboro, Math.Max(1, h / 400));
            g.DrawLine(pen, split, h * 0.06f, split, h * 0.94f);
            var right = new Rectangle(split, 0, w - split, h);
            if (clip is not { } c || c.IntersectsWith(right)) DrawQrColumn(g, right, h);
        }
        else DrawQrColumn(g, new Rectangle(0, 0, w, h), h);
    }

    static void DrawText(Graphics g, string text, float px, bool bold, Color color, Rectangle r, TextFormatFlags align)
    {
        if (!g.IsVisible(r)) return; // outside the part being repainted
        using var f = new Font("Leelawadee UI", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        TextRenderer.DrawText(g, text, f, r, color, align | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
    }

    void DrawQrColumn(Graphics g, Rectangle area, int h)
    {
        float Height(List<Line> ls) => ls.Sum(l => h * l.Size * 1.45f);
        int room = modules == null ? 0 : (int)Math.Min(area.Width * 0.9f, h - Height(above) - Height(below) - h * 0.14f);
        int n = modules?.GetLength(0) ?? 1, px = Math.Max(1, room / n), img = modules == null ? 0 : px * n;
        float y = area.Y + (h - Height(above) - img - Height(below)) / 2;
        void Draw(Line l)
        {
            int lh = (int)(h * l.Size * 1.45f);
            DrawText(g, l.Text, h * l.Size, l.Bold, l.Color ?? Color.Black, new Rectangle(area.X, (int)y, area.Width, lh), TextFormatFlags.HorizontalCenter);
            y += lh;
        }
        above.ForEach(Draw);
        if (modules != null)
        {
            y += h * 0.02f;
            int x0 = area.X + (area.Width - img) / 2, y0 = (int)y;
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                    if (modules[r, c]) g.FillRectangle(Brushes.Black, x0 + c * px, y0 + r * px, px, px);
            y += img + h * 0.02f;
        }
        below.ForEach(Draw);
    }

    // The bill's items as a table, then the totals. Rows that do not fit
    // scroll by themselves; the text never gets smaller.
    void DrawBill(Graphics g, Rectangle area, int h)
    {
        var b = bill!;
        int pad = (int)(area.Width * 0.05f), x = area.X + pad, tw = area.Width - pad * 2;
        float fs = h * 0.03f, hs = h * 0.022f;
        int rowH = (int)(fs * 1.65f), headH = (int)(hs * 1.8f);
        // name | quantity | unit price | amount
        int cAmt = (int)(tw * 0.19f), cPrice = (int)(tw * 0.17f), cQty = (int)(tw * 0.17f), cName = tw - cAmt - cPrice - cQty;
        int xQty = x + cName, xPrice = xQty + cQty, xAmt = xPrice + cPrice;
        var gray = Color.FromArgb(100, 100, 100);
        var line = new Pen(Color.Gainsboro, Math.Max(1, h / 540));

        int y = (int)(h * 0.06f);
        DrawText(g, "รายการสินค้า " + b.Lines.Count + " รายการ · " + b.DocNo, h * 0.036f, true, Color.Black, new Rectangle(x, y, tw, (int)(h * 0.06f)), TextFormatFlags.Left);
        y += (int)(h * 0.075f);
        DrawText(g, "รายการ", hs, false, gray, new Rectangle(x, y, cName, headH), TextFormatFlags.Left);
        DrawText(g, "จำนวน", hs, false, gray, new Rectangle(xQty, y, cQty, headH), TextFormatFlags.Right);
        DrawText(g, "ราคา/หน่วย", hs, false, gray, new Rectangle(xPrice, y, cPrice, headH), TextFormatFlags.Right);
        DrawText(g, "ยอดเงิน", hs, false, gray, new Rectangle(xAmt, y, cAmt, headH), TextFormatFlags.Right);
        y += headH;
        g.DrawLine(line, x, y, x + tw, y);

        // Totals block at the bottom.
        var sums = new List<(string Label, decimal Value)>();
        if (b.Discount != 0 || b.Vat != 0) sums.Add(("รวมเป็นเงิน", b.Amount));
        if (b.Discount != 0) sums.Add(("ส่วนลด", -b.Discount));
        if (b.Vat != 0) sums.Add(("ภาษีมูลค่าเพิ่ม", b.Vat));
        int sumH = (int)(h * 0.045f), totalH = (int)(h * 0.09f);
        int bottom = h - (int)(h * 0.06f) - totalH - sums.Count * sumH - (int)(h * 0.02f);

        // The rows: all of them when they fit, else a window that scrolls.
        int viewH = Math.Max(rowH, (bottom - y) / rowH * rowH);
        int contentH = b.Lines.Count * rowH;
        var view = new Rectangle(x, y, tw, Math.Min(viewH, contentH));
        scrollMax = Math.Max(0, contentH - viewH);
        int bar = Math.Max(3, h / 270);
        scrollArea = Rectangle.Inflate(new Rectangle(x, y, tw + pad / 2 + bar, view.Height), 0, 1);
        int off = scrollMax == 0 ? 0 : (int)Math.Round(scrollMax * ScrollPosition(scrollMax, rowH));
        scrollRow = rowH;
        drawnOff = off;
        // All rows are drawn once into a picture; each scroll step only
        // copies the visible slice of it (cheap on a slow POS PC).
        if (rows == null || rows.Width != tw || rows.Height != contentH)
        {
            rows?.Dispose();
            rows = new Bitmap(tw, contentH, System.Drawing.Imaging.PixelFormat.Format32bppPArgb); // fastest to copy
            using var rg = Graphics.FromImage(rows);
            rg.Clear(Color.White);
            rg.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using var shade = new SolidBrush(Color.FromArgb(244, 247, 249));
            int nx = 0, nQty = cName, nPrice = nQty + cQty, nAmt = nPrice + cPrice;
            for (int i = 0; i < b.Lines.Count; i++)
            {
                var l = b.Lines[i];
                int ry = i * rowH;
                if (i % 2 == 1) rg.FillRectangle(shade, 0, ry, tw, rowH);
                var name = (i + 1) + ". " + l.Name + (l.Disc != "" ? " (ลด " + l.Disc + ")" : "");
                DrawText(rg, name, fs, false, Color.Black, new Rectangle(nx, ry, cName, rowH), TextFormatFlags.Left);
                DrawText(rg, Money.Qty(l.Qty) + " " + l.Unit, fs, false, Color.Black, new Rectangle(nQty, ry, cQty, rowH), TextFormatFlags.Right);
                DrawText(rg, Money.Baht(l.Price), fs, false, Color.Black, new Rectangle(nPrice, ry, cPrice, rowH), TextFormatFlags.Right);
                DrawText(rg, Money.Baht(l.Amount), fs, false, Color.Black, new Rectangle(nAmt, ry, cAmt, rowH), TextFormatFlags.Right);
            }
        }
        var saved = g.Save();
        g.SetClip(view);
        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        g.DrawImage(rows, view, new Rectangle(0, off, tw, view.Height), GraphicsUnit.Pixel);
        g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver;
        if (scrollMax > 0)
        {
            // Fade at an edge that has more rows behind it, and a scroll bar.
            int fade = rowH * 2 / 3;
            if (off > 0)
                using (var top = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(x, view.Y - 1, tw, fade + 2), Color.White, Color.FromArgb(0, Color.White), 90f))
                    g.FillRectangle(top, x, view.Y, tw, fade);
            if (off < scrollMax)
                using (var bot = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(x, view.Bottom - fade - 1, tw, fade + 2), Color.FromArgb(0, Color.White), Color.White, 90f))
                    g.FillRectangle(bot, x, view.Bottom - fade, tw, fade);
        }
        g.Restore(saved);
        if (scrollMax > 0)
        {
            int bx = x + tw + pad / 4;
            g.FillRectangle(Brushes.White, bx, view.Y, bar, view.Height);
            using var track = new SolidBrush(Color.FromArgb(235, 235, 235));
            using var thumb = new SolidBrush(Color.FromArgb(150, 165, 175));
            g.FillRectangle(track, bx, view.Y, bar, view.Height);
            int th = Math.Max(bar * 4, view.Height * view.Height / contentH);
            g.FillRectangle(thumb, bx, view.Y + (view.Height - th) * off / scrollMax, bar, th);
        }
        y = view.Bottom;
        g.DrawLine(line, x, y, x + tw, y);

        y = Math.Max(y + (int)(h * 0.02f), bottom);
        foreach (var (label, value) in sums)
        {
            DrawText(g, label, h * 0.028f, false, gray, new Rectangle(x, y, tw - cAmt, sumH), TextFormatFlags.Right);
            DrawText(g, Money.Baht(value), h * 0.028f, false, Color.Black, new Rectangle(xAmt, y, cAmt, sumH), TextFormatFlags.Right);
            y += sumH;
        }
        DrawText(g, "ยอดรวมทั้งสิ้น", h * 0.04f, true, Color.Black, new Rectangle(x, y, tw / 2, totalH), TextFormatFlags.Left);
        DrawText(g, Money.Baht(b.Net) + " บาท", h * 0.06f, true, Ui.Teal, new Rectangle(x + tw / 3, y, tw - tw / 3, totalH), TextFormatFlags.Right);
        line.Dispose();
    }

    // 0 = top, 1 = bottom, from the clock: hold, down slowly, hold, up faster.
    double ScrollPosition(int max, int rowH)
    {
        double down = max / (rowH * RowsPerSecond), up = down / UpFaster;
        double t = clock.Elapsed.TotalSeconds % (HoldTop + down + HoldBottom + up);
        if (t < HoldTop) return 0;
        t -= HoldTop;
        if (t < down) return t / down;
        t -= down;
        if (t < HoldBottom) return 1;
        return 1 - (t - HoldBottom) / up;
    }


    // What the customer sees above and below the QR. With the items beside
    // it the note and the hint go on two lines (the column is narrower).
    public static (List<Line> Above, List<Line> Below) Texts(string title, string detail, decimal amount, string note, bool items)
    {
        List<Line> above = [new(title, 0.045f, true)];
        if (detail != "") above.Add(new(detail, 0.028f, false, Color.DimGray));
        List<Line> below = items
            ? [new(Money.Baht(amount) + " บาท", 0.07f, true, Ui.Teal), new(note, 0.028f), new("สแกนด้วยแอปธนาคาร ยอดเงินขึ้นให้อัตโนมัติ", 0.026f, false, Color.DimGray)]
            : [new(Money.Baht(amount) + " บาท", 0.075f, true, Ui.Teal), new((note != "" ? note + " · " : "") + "สแกนด้วยแอปธนาคาร ยอดเงินขึ้นให้อัตโนมัติ", 0.03f)];
        return (above, below);
    }

    // How a QR looks on that screen (--preview). Not a payment QR: the text
    // is only as long as a PromptPay payload, so the squares are as small.
    public static readonly string SamplePayload = string.Concat(Enumerable.Repeat("NGERNKAO TEST - not a payment. ", 3));

    public static CustomerView Sample(Screen s, ExpressData.Bill? bill)
    {
        var (above, below) = Texts("ตัวอย่างจอลูกค้า (ไม่ใช่ QR รับเงิน)", CustomerScreen.Describe(s), bill?.Net ?? 1234, bill?.DocNo ?? "1S6900000", bill != null);
        return new(s, SamplePayload, above, below, bill);
    }

    // "จอลูกค้า" on that screen for a few seconds, from the settings window.
    public static void Identify(Screen s)
    {
        var v = new CustomerView(s, null,
            [new("จอลูกค้า", 0.14f, true, Ui.Teal)],
            [new(AppInfo.ThaiName + " จะแสดง QR ที่จอนี้", 0.05f), new(CustomerScreen.Describe(s), 0.035f, false, Color.DimGray)]);
        v.Show();
        var t = new System.Windows.Forms.Timer { Interval = 3000 };
        t.Tick += (_, _) => { t.Dispose(); v.Close(); v.Dispose(); };
        t.Start();
    }
}
