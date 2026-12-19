using System.Text.Json.Serialization;

namespace NgernKao;

// One bank account that receives the money: shown to the cashier and the
// customer, and the PromptPay ID that goes into the QR.
public sealed class Account
{
    // e.g. the shop's name as the customer will see it in the bank app.
    public string Name { get; set; } = "";
    // e.g. "ธนาคาร … เลขที่บัญชี xxx-x-xxxxx-x": shown only, not in the QR.
    public string Detail { get; set; } = "";
    // Mobile number, 13-digit tax ID / national ID, 15-digit e-wallet ID, or
    // the text of a shop QR (000201…, see ShopQr).
    public string PromptPayId { get; set; } = "";

    // On a cashier PC with NgernKaoServer: the server's id of the account and
    // its masked number (the PromptPay ID itself stays on the owner's PC).
    [JsonIgnore] public string Id { get; set; } = "";
    [JsonIgnore] public string Mask { get; set; } = "";
    [JsonIgnore] public string Masked => Mask != "" ? Mask : MaskOf(PromptPayId);
    // "พร้อมเพย์ 08x-xxx-5678" or "QR ร้านค้า ···1234".
    [JsonIgnore] public string PayTo => Mask != "" ? Payee.LabelOf(Mask) : Payee.Label(PromptPayId);

    public static string MaskOf(string stored) =>
        Payee.IsShopQr(stored) ? ShopQr.Parse(stored, out _)?.Mask ?? "QR ร้านค้า (ใช้ไม่ได้)" : PromptPay.Mask(stored);

    public override string ToString() => Name + " · " + PayTo + (Detail != "" ? " · " + Detail : "");
}
