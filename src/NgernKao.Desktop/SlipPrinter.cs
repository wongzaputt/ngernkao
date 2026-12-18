using System.Drawing.Printing;

namespace NgernKao;

// Prints Slip's rows on a Windows printer: an 80 mm (72 mm printable) or
// 58 mm (48 mm printable) thermal printer with its Windows driver. Black
// only (thermal printers print grey badly), Tahoma for Thai. The paper is
// asked for exactly as long as the slip; a driver that ignores that gets
// the slip over several pages instead of cut off.
public static class SlipPrinter
{
    const string FontName = "Tahoma";

    public static List<string> Printers()
    {
        var list = new List<string>();
        try { foreach (string p in PrinterSettings.InstalledPrinters) list.Add(p); } catch { }
        return list;
    }

    public static void Print(string printer, int paperMm, List<SlipRow> rows, string payload)
    {
        if (printer == "") throw new InvalidOperationException("ยังไม่ได้เลือกเครื่องพิมพ์ในหน้าตั้งค่า");
        var modules = Ui.QrModules(payload);
        using var doc = new PrintDocument();
        doc.PrinterSettings.PrinterName = printer;
        if (!doc.PrinterSettings.IsValid) throw new InvalidOperationException("ไม่พบเครื่องพิมพ์ \"" + printer + "\"");
        doc.DocumentName = AppInfo.Name + " slip";
        doc.PrintController = new StandardPrintController(); // no "Printing page 1" window
        doc.OriginAtMargins = false;
        doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
        float width = paperMm == 58 ? 48f : 72f;

        // The slip's length, measured on the printer, as the paper size.
        try
        {
            using var mg = doc.PrinterSettings.CreateMeasurementGraphics(doc.DefaultPageSettings);
            mg.PageUnit = GraphicsUnit.Millimeter;
            float total = 4 + rows.Sum(r => Height(mg, r, width, modules));
            int w = (int)Math.Round(paperMm / 25.4 * 100), h = (int)Math.Round((total + 8) / 25.4 * 100);
            doc.DefaultPageSettings.PaperSize = new PaperSize("NgernKao " + paperMm + "mm", w, Math.Max(h, 100));
        }
        catch { } // the driver's own paper size then

        int next = 0;
        doc.PrintPage += (_, e) =>
        {
            var g = e.Graphics!;
            g.PageUnit = GraphicsUnit.Millimeter;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
            var area = e.PageSettings.PrintableArea; // hundredths of an inch
            float areaW = area.Width * 0.254f, areaH = area.Height * 0.254f;
            float w = areaW > 20 ? Math.Min(width, areaW) : width;
            float x = areaW > w ? (areaW - w) / 2 : 0;
            float y = 2;
            while (next < rows.Count)
            {
                float h = Height(g, rows[next], w, modules);
                if (y + h > areaH && y > 2) { e.HasMorePages = true; return; }
                Draw(g, rows[next], x, y, w, modules);
                y += h;
                next++;
            }
            e.HasMorePages = false;
        };
        doc.Print();
    }

    static Font FontOf(SlipRow r) => new(FontName, r.Size, r.Bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);

    static float QrSize(float width) => Math.Min(width * 0.8f, 46f);

    static float Height(Graphics g, SlipRow r, float width, bool[,] modules)
    {
        switch (r.Kind)
        {
            case SlipKind.Rule: return 2.5f;
            case SlipKind.Space: return 3f;
            case SlipKind.Qr: return QrSize(width) + 3f;
        }
        using var f = FontOf(r);
        if (r.Kind == SlipKind.Pair)
        {
            var right = g.MeasureString(r.Right, f);
            var left = g.MeasureString(r.Left, f, new SizeF(Math.Max(10, width - right.Width - 2), 1000));
            return Math.Max(left.Height, right.Height) + 0.3f;
        }
        return g.MeasureString(r.Left, f, new SizeF(width, 1000)).Height + 0.3f;
    }

    static void Draw(Graphics g, SlipRow r, float x, float y, float width, bool[,] modules)
    {
        switch (r.Kind)
        {
            case SlipKind.Space:
                return;
            case SlipKind.Rule:
                using (var pen = new Pen(Color.Black, 0.25f) { DashPattern = [6f, 4f] })
                    g.DrawLine(pen, x, y + 1.2f, x + width, y + 1.2f);
                return;
            case SlipKind.Qr:
                DrawQr(g, modules, x + (width - QrSize(width)) / 2, y + 1.5f, QrSize(width));
                return;
        }
        using var f = FontOf(r);
        if (r.Kind == SlipKind.Pair)
        {
            var right = g.MeasureString(r.Right, f);
            g.DrawString(r.Left, f, Brushes.Black, new RectangleF(x, y, Math.Max(10, width - right.Width - 2), 1000));
            using var rf = new StringFormat { Alignment = StringAlignment.Far };
            g.DrawString(r.Right, f, Brushes.Black, new RectangleF(x, y, width, right.Height + 1), rf);
            return;
        }
        using var sf = new StringFormat { Alignment = r.Center ? StringAlignment.Center : StringAlignment.Near };
        g.DrawString(r.Left, f, Brushes.Black, new RectangleF(x, y, width, 1000), sf);
    }

    // Each square a whole number of printer dots, so every square prints the
    // same size and the QR scans easily.
    static void DrawQr(Graphics g, bool[,] m, float x, float y, float size)
    {
        int n = m.GetLength(0);
        float dpi = g.DpiX > 0 ? g.DpiX : 203f;
        int dots = Math.Max(1, (int)Math.Floor(size / 25.4f * dpi / n));
        float cell = dots * 25.4f / dpi;
        float off = (size - cell * n) / 2;
        var old = g.SmoothingMode;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
                if (m[r, c]) g.FillRectangle(Brushes.Black, x + off + c * cell, y + off + r * cell, cell, cell);
        g.SmoothingMode = old;
    }
}
