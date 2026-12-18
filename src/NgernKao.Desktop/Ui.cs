using QRCoder;

namespace NgernKao;

public static class Ui
{
    public static readonly Color Teal = Color.FromArgb(21, 94, 117);
    public static readonly Color Red = Color.FromArgb(185, 28, 28);
    public static readonly Color Green = Color.FromArgb(21, 128, 61);

    // Fonts in pixels of the screen the window opens on: size is in points
    // as at 100 %, times that screen's scale (125 %, 150 %, 200 %), so the
    // text grows exactly as much as the boxes around it (S).
    public static Font F(float size, FontStyle style = FontStyle.Regular) => new("Leelawadee UI", size * 96f / 72f * Scale, style, GraphicsUnit.Pixel);

    public static float Scale => Native.ScaleOf(WorkArea);
    // A size laid out for 100 %, in pixels of that screen.
    public static int S(int v) => (int)Math.Round(v * Scale);

    // Where this program's windows open: the working area of the screen
    // Express is on, set at each Ctrl+Alt+Q (null = the screen under the mouse).
    public static Rectangle? Work;
    public static Rectangle WorkArea => Work ?? Screen.FromPoint(Cursor.Position).WorkingArea;

    // Express's screen, but never the customer's: Express dragged onto the
    // customer screen sends the windows to the main screen instead.
    public static void Aim(IntPtr express, Screen? customer)
    {
        var s = express != IntPtr.Zero ? Screen.FromHandle(express) : Screen.FromPoint(Cursor.Position);
        if (customer != null && s.DeviceName == customer.DeviceName)
            s = Screen.AllScreens.Where(x => x.DeviceName != customer.DeviceName).OrderByDescending(x => x.Primary).FirstOrDefault() ?? s;
        Work = s.WorkingArea;
    }

    // Opens f centred in WorkArea, kept inside it. The window is laid out for
    // that screen's scale (S, F), so Windows' own rescaling on a DPI change is
    // turned off (it would scale it twice).
    public static void Place(Form f)
    {
        f.StartPosition = FormStartPosition.Manual;
        f.Location = WorkArea.Location;
        f.AutoScaleMode = AutoScaleMode.None;
        f.DpiChanged += (_, e) => e.Cancel = true;
        f.Load += (_, _) =>
        {
            var w = WorkArea;
            var sz = f.Size;
            f.Location = new Point(w.Left + Math.Max(0, (w.Width - sz.Width) / 2), w.Top + Math.Max(0, (w.Height - sz.Height) / 2));
        };
    }

    // A message on top of Express, closed with Enter / Esc.
    public static void Message(string text, bool error = true)
    {
        using var f = MessageForm(text, error);
        f.ShowDialog();
    }

    public static Form MessageForm(string text, bool error = true)
    {
        var f = new Form
        {
            Text = AppInfo.Title,
            TopMost = true,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = true,
            BackColor = Color.White,
        };
        Place(f);
        var msg = (error ? "⚠ " : "") + text;
        var font = F(16);
        int pad = S(24);
        // Measured and sized by hand: an auto-sized window cut long messages off.
        var size = TextRenderer.MeasureText(msg, font, new Size(S(700), 0), TextFormatFlags.WordBreak);
        int w = Math.Max(size.Width + S(8), S(320));
        var label = new Label
        {
            Text = msg,
            Font = font,
            ForeColor = error ? Red : Color.Black,
            AutoSize = false,
            Bounds = new Rectangle(pad, pad, w, size.Height + S(4)),
        };
        var ok = new Button { Text = "ตกลง (Enter)", Font = F(13), Bounds = new Rectangle(pad + (w - S(200)) / 2, label.Bottom + S(18), S(200), S(48)), DialogResult = DialogResult.OK };
        f.Controls.AddRange([label, ok]);
        f.ClientSize = new Size(w + pad * 2, ok.Bottom + pad);
        f.AcceptButton = ok;
        f.CancelButton = ok;
        f.Shown += (_, _) => { f.Activate(); ok.Focus(); };
        return f;
    }

    // The QR as SVG for the tablet: one path, a row's run of dark squares at
    // a time, on a white square with the quiet zone.
    public static string QrSvg(string payload)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var m = data.ModuleMatrix;
        int n = m.Count;
        var sb = new System.Text.StringBuilder();
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 ").Append(n).Append(' ').Append(n)
          .Append("\" shape-rendering=\"crispEdges\"><rect width=\"").Append(n).Append("\" height=\"").Append(n).Append("\" fill=\"#fff\"/><path fill=\"#000\" d=\"");
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                if (!m[r][c]) continue;
                int start = c;
                while (c + 1 < n && m[r][c + 1]) c++;
                int len = c - start + 1;
                sb.Append('M').Append(start).Append(' ').Append(r).Append('h').Append(len).Append("v1h-").Append(len).Append('z');
            }
        sb.Append("\"/></svg>");
        return sb.ToString();
    }

    // The QR's squares (quiet zone included); true = dark. For the printer.
    public static bool[,] QrModules(string payload)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        int n = data.ModuleMatrix.Count;
        var mod = new bool[n, n];
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
                mod[r, c] = data.ModuleMatrix[r][c];
        return mod;
    }

    // The QR as a picture with whole-pixel squares.
    public static Bitmap QrBitmap(string payload, int size)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(Math.Max(4, size / (data.ModuleMatrix.Count + 2)));
        using var ms = new MemoryStream(png);
        using var tmp = new Bitmap(ms);
        return new Bitmap(tmp); // not tied to the stream
    }
}
