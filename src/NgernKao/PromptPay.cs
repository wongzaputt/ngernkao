using System.Globalization;
using System.Text;

namespace NgernKao;

public enum PromptPayKind { Phone, TaxId, EWallet }

// Thai QR Payment (PromptPay): the EMVCo merchant-presented QR text of the
// Bank of Thailand standard. The QR is only text: the PromptPay ID, the
// currency (764 = baht), the amount and a CRC16 check. Every Thai bank app
// reads it and fills in the amount; no bank API is involved. The money goes
// to the bank account the PromptPay ID is registered to.
public static class PromptPay
{
    // The largest amount a QR is made for.
    public const decimal MaxAmount = 99_999_999.99m;

    const string Aid = "A000000677010111"; // PromptPay credit transfer (tag 29)

    // Keeps the digits of a PromptPay ID (dashes and spaces dropped) and tells its kind:
    // a 10-digit mobile number 0XXXXXXXXX, a 13-digit national ID / tax ID or a 15-digit e-wallet ID.
    public static bool TryNormalize(string? id, out string digits, out PromptPayKind kind, out string error)
    {
        digits = "";
        kind = PromptPayKind.Phone;
        error = "";
        var sb = new StringBuilder();
        foreach (var ch in id ?? "")
        {
            if (ch is >= '0' and <= '9') sb.Append(ch);
            else if (ch is '-' or ' ') continue;
            else
            {
                error = "พร้อมเพย์ต้องเป็นตัวเลขเท่านั้น";
                return false;
            }
        }
        var d = sb.ToString();
        switch (d.Length)
        {
            case 10 when d[0] == '0': kind = PromptPayKind.Phone; break;
            case 13: kind = PromptPayKind.TaxId; break;
            case 15: kind = PromptPayKind.EWallet; break;
            default:
                error = "พร้อมเพย์ต้องเป็นเบอร์มือถือ 10 หลัก เลขประจำตัวผู้เสียภาษี/บัตรประชาชน 13 หลัก หรือ e-Wallet 15 หลัก";
                return false;
        }
        digits = d;
        return true;
    }

    // The QR text for id and amount (baht, rounded to satang). An amount of 0
    // makes a static QR where the payer types the amount.
    public static string Payload(string id, decimal amount)
    {
        if (!TryNormalize(id, out var digits, out var kind, out var error)) throw new ArgumentException(error, nameof(id));
        if (amount < 0 || amount > MaxAmount) throw new ArgumentOutOfRangeException(nameof(amount), "ยอดเงินไม่ถูกต้อง");
        var sub = kind switch
        {
            PromptPayKind.Phone => Tlv("01", "0066" + digits[1..]), // 0812345678 → 0066812345678
            PromptPayKind.TaxId => Tlv("02", digits),
            _ => Tlv("03", digits),
        };
        var baht = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        bool withAmount = baht > 0;
        var s = Tlv("00", "01")
              + Tlv("01", withAmount ? "12" : "11") // 12 = one payment of this amount, 11 = reusable
              + Tlv("29", Tlv("00", Aid) + sub)
              + Tlv("53", "764");
        if (withAmount) s += Tlv("54", baht.ToString("0.00", CultureInfo.InvariantCulture));
        s += Tlv("58", "TH") + "6304";
        return s + Crc16(s).ToString("X4");
    }

    static string Tlv(string tag, string value) => tag + value.Length.ToString("00", CultureInfo.InvariantCulture) + value;

    // CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF), the EMVCo check, over the
    // text up to and including "6304".
    public static ushort Crc16(string s)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.ASCII.GetBytes(s))
        {
            crc ^= (ushort)(b << 8);
            for (int i = 0; i < 8; i++)
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc;
    }

    // The kind of ID and its last digits only, e.g. "xxx-xxx-5678", for screens.
    public static string Mask(string? id)
    {
        if (!TryNormalize(id, out var d, out var kind, out _)) return "";
        return kind switch
        {
            PromptPayKind.Phone => "xxx-xxx-" + d[6..],
            PromptPayKind.TaxId => "x-xxxx-xxxxx-" + d[10..12] + "-" + d[12..],
            _ => new string('x', 11) + d[11..],
        };
    }
}
