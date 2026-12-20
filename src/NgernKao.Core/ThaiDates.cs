using System.Globalization;
using System.Text.RegularExpressions;

namespace NgernKao;

// Dates on the screens are shown in the Buddhist year (พ.ศ. = ค.ศ. + 543);
// files and the log keep the Christian year. A date may be typed either way:
// 20122569, 20/12/2569, 20-12-2026, 20.12.2026 (or 20/12: this year).
public static partial class ThaiDates
{
    public const int Offset = 543;
    public static readonly string[] Months =
        ["มกราคม", "กุมภาพันธ์", "มีนาคม", "เมษายน", "พฤษภาคม", "มิถุนายน", "กรกฎาคม", "สิงหาคม", "กันยายน", "ตุลาคม", "พฤศจิกายน", "ธันวาคม"];

    [GeneratedRegex(@"^(\d{1,2})[/\-. ](\d{1,2})(?:[/\-. ](\d{4}))?$")]
    private static partial Regex Separated();
    [GeneratedRegex(@"^(\d{2})(\d{2})(\d{4})$")]
    private static partial Regex Digits();

    public static DateTime? Parse(string? text, DateTime? today = null)
    {
        var s = (text ?? "").Trim();
        var m = Separated().Match(s);
        if (!m.Success) m = Digits().Match(s);
        if (!m.Success) return null;
        int d = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        int mo = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        int y = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : (today ?? DateTime.Today).Year;
        if (y > 2400) y -= Offset; // พ.ศ.
        if (y < 2000 || y > 2200 || mo < 1 || mo > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo)) return null;
        return new DateTime(y, mo, d);
    }

    // 20/12/2569
    public static string Show(DateTime d) => d.ToString("dd/MM/", CultureInfo.InvariantCulture) + (d.Year + Offset).ToString(CultureInfo.InvariantCulture);

    // "2026-12-20 08:45:00" (as the log keeps it) → "2569-12-20 08:45:00"
    public static string Stamp(string? at)
    {
        var s = at ?? "";
        return s.Length >= 4 && int.TryParse(s.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y) && y < 2400
            ? (y + Offset).ToString(CultureInfo.InvariantCulture) + s[4..]
            : s;
    }

    public static string Stamp(DateTime t) => Stamp(t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
}
