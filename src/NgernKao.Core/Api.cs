namespace NgernKao;

// What NgernKaoClient and NgernKaoServer send each other (JSON, camelCase).
// The client never holds a PromptPay ID: it gets names and masked numbers,
// asks for a QR by account id, and the server makes the QR.
public static class Api
{
    public sealed record PairRequest(string Code, string Name, string Machine, string User, string Version);
    public sealed record PairResponse(string DeviceId, string DeviceName, string Key);

    public sealed record AccountView(string Id, string Name, string Detail, string Mask);
    // Seen: the QRs made before for the bill asked about (GET api/info?doc=…).
    // ExpressFolder / ShowItems: set by the owner (null from servers before 0.7).
    public sealed record InfoResponse(string DeviceId, string Device, List<AccountView> Accounts, string DefaultAccountId,
                                      bool TabletOnly, decimal MaxAmount, int Tablets, string Shop, List<SeenView>? Seen = null,
                                      string? ExpressFolder = null, bool? ShowItems = null);
    public sealed record SeenView(DateTime At, decimal Amount, string Where);

    public sealed record ItemDto(string Name, decimal Qty, string Unit, decimal Price, string Disc, decimal Amount);
    public sealed record BillDto(string DocNo, List<ItemDto> Items, decimal Amount, decimal Discount, decimal Vat, decimal Net, DateTime? Date);

    // Note: what the screens show beside the QR (e.g. the bill number).
    public sealed record QrRequest(string AccountId, decimal Amount, string DocNo, string Note, string User, string Machine,
                                   string Version, BillDto? Bill);
    // Payload is null on a PC set to "scan on the tablet only".
    // Repeat: which QR of this bill it is (1 = the first; 0 = no bill number).
    public sealed record QrResponse(string QrId, string? Payload, decimal Amount, string Title, string Detail, bool TabletOnly, int Tablets, int Repeat = 0);

    public sealed record ErrorResponse(string Error);

    public static BillDto ToDto(ExpressData.Bill b) =>
        new(b.DocNo, b.Lines.Select(l => new ItemDto(l.Name, l.Qty, l.Unit, l.Price, l.Disc, l.Amount)).ToList(), b.Amount, b.Discount, b.Vat, b.Net, b.Date);

    public static ExpressData.Bill FromDto(BillDto d) =>
        new(d.DocNo, (d.Items ?? []).Take(500).Select(i => new ExpressData.Line(i.Name ?? "", i.Qty, i.Unit ?? "", i.Price, i.Disc ?? "", i.Amount)).ToList(),
            d.Amount, d.Discount, d.Vat, d.Net, "", d.Date);
}
