using System.Globalization;
using System.Text.RegularExpressions;

namespace NgernKao;

public static partial class Money
{
    // A money box: digits, optional thousands commas, up to two decimals.
    [GeneratedRegex(@"^\d{1,3}(,?\d{3})*(\.\d{1,2})?$")]
    private static partial Regex MoneyText();

    // Reads an amount exactly as Express shows it ("3,300.00"); anything else
    // (blank, negative, letters, three decimals) is refused.
    public static bool TryParse(string? s, out decimal amount)
    {
        amount = 0;
        s = (s ?? "").Trim();
        if (!MoneyText().IsMatch(s)) return false;
        return decimal.TryParse(s.Replace(",", ""), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount);
    }

    public static string Baht(decimal v) => v.ToString("#,##0.00", CultureInfo.InvariantCulture);
}
