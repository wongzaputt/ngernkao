using System.Drawing.Imaging;
using ZXing;
using ZXing.Common;

namespace NgernKao;

// Reads the text of a QR in a picture: the shop QR as saved from the bank's
// app (often a card with the QR, the shop's name and a logo).
public static class QrReader
{
    public static string? Read(byte[] image)
    {
        try
        {
            using var ms = new MemoryStream(image);
            using var bmp = new Bitmap(ms);
            return Read(bmp);
        }
        catch { return null; }
    }

    public static string? Read(Image image)
    {
        // As it is, then smaller (a phone screenshot can be too big to find the QR's corners).
        foreach (var width in new[] { 0, 1200, 800 })
        {
            if (width != 0 && image.Width <= width) continue;
            using var bmp = width == 0 ? new Bitmap(image) : new Bitmap(image, width, Math.Max(1, image.Height * width / image.Width));
            if (Decode(bmp) is string s) return s;
        }
        return null;
    }

    static string? Decode(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] bytes;
        try
        {
            bytes = new byte[data.Stride * bmp.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
        }
        finally { bmp.UnlockBits(data); }
        var source = new RGBLuminanceSource(bytes, data.Stride / 4, bmp.Height, RGBLuminanceSource.BitmapFormat.BGRA32);
        var reader = new BarcodeReaderGeneric
        {
            AutoRotate = true,
            Options = new DecodingOptions { PossibleFormats = [BarcodeFormat.QR_CODE], TryHarder = true, CharacterSet = "UTF-8" },
        };
        return reader.Decode(source)?.Text?.Trim();
    }
}
