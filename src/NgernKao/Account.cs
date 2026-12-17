namespace NgernKao;

// One bank account that receives the money: shown to the cashier and the
// customer, and the PromptPay ID that goes into the QR.
public sealed class Account
{
    // e.g. the shop's name as the customer will see it in the bank app.
    public string Name { get; set; } = "";
    // e.g. "ธนาคาร … เลขที่บัญชี xxx-x-xxxxx-x": shown only, not in the QR.
    public string Detail { get; set; } = "";
    // Mobile number, 13-digit tax ID / national ID, or 15-digit e-wallet ID.
    public string PromptPayId { get; set; } = "";

    public override string ToString() => Name + " · พร้อมเพย์ " + PromptPay.Mask(PromptPayId) + (Detail != "" ? " · " + Detail : "");
}
