using System.Globalization;
using System.Text;

namespace NgernKao;

// A minimal reader for the dBASE/FoxPro tables Express keeps. Opened read
// only and shared, so Express keeps writing while it is read. Text is Thai
// code page 874 (TIS-620); 'B' fields are 8-byte doubles.
public sealed class Dbf : IDisposable
{
    static readonly Encoding Thai;
    static Dbf()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Thai = Encoding.GetEncoding(874);
    }

    readonly FileStream fs;
    readonly int count, headerLen, recLen;
    readonly Dictionary<string, (int Off, char Type, int Len)> fields = new(StringComparer.OrdinalIgnoreCase);

    public Dbf(string path)
    {
        fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        var h = new byte[32];
        fs.ReadExactly(h);
        count = BitConverter.ToInt32(h, 4);
        headerLen = BitConverter.ToUInt16(h, 8);
        recLen = BitConverter.ToUInt16(h, 10);
        int off = 1; // byte 0 of a record is the deleted flag
        var d = new byte[32];
        while (fs.Position + 32 <= headerLen)
        {
            fs.ReadExactly(d, 0, 1);
            if (d[0] == 0x0D) break;
            fs.ReadExactly(d, 1, 31);
            var name = Encoding.ASCII.GetString(d, 0, 11).Split('\0')[0];
            fields[name] = (off, (char)d[11], d[16]);
            off += d[16];
        }
        if (recLen <= 0 || off > recLen) throw new InvalidDataException(Path.GetFileName(path) + " อ่านโครงสร้างไม่ได้");
    }

    public bool Has(string field) => fields.ContainsKey(field);

    // The last n records, oldest first (new bills are at the end of the file).
    public IEnumerable<Rec> Tail(int n)
    {
        long have = Math.Min(count, (fs.Length - headerLen) / recLen);
        long start = Math.Max(0, have - n);
        fs.Seek(headerLen + start * recLen, SeekOrigin.Begin);
        var buf = new byte[(have - start) * recLen];
        fs.ReadExactly(buf);
        for (int i = 0; i < have - start; i++) yield return new Rec(this, buf, i * recLen);
    }

    public readonly struct Rec(Dbf dbf, byte[] buf, int pos)
    {
        public bool Deleted => buf[pos] == (byte)'*';

        public bool Has(string name) => dbf.fields.ContainsKey(name);

        public string S(string name)
        {
            var f = dbf.fields[name];
            return Thai.GetString(buf, pos + f.Off, f.Len).Replace('\u00A0', ' ').Replace('\0', ' ').Trim();
        }

        public decimal B(string name, int dec = 2)
        {
            var f = dbf.fields[name];
            double v = f.Type switch
            {
                'B' => BitConverter.ToDouble(buf, pos + f.Off),
                'N' or 'F' => double.TryParse(Encoding.ASCII.GetString(buf, pos + f.Off, f.Len).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0,
                _ => 0,
            };
            return double.IsFinite(v) ? Math.Round((decimal)v, dec) : 0;
        }
    }

    public void Dispose() => fs.Dispose();
}
