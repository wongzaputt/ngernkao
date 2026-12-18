namespace NgernKao;

// The settings of this Windows user, in %APPDATA%\NgernKao\config.json.
// Nothing about a shop is built into the program. The receiving accounts are
// here only until the owner sets a PIN; then they live in the Vault.
public sealed class Config : LocalSettings
{
    // Before a PIN is set (and from version 0.2): moved to the Vault by the first PIN.
    public List<Account> Accounts { get; set; } = [];
    // The account chosen first in the confirm window (index in the accounts).
    public int DefaultAccount { get; set; }
    // A tablet on the shop's Wi-Fi as the customer screen (TabletServer):
    // the page answers only to the key in its link.
    public bool Tablet { get; set; }
    public int TabletPort { get; set; } = DefaultTabletPort;
    public string TabletKey { get; set; } = "";

    public const int DefaultTabletPort = 8765;

    protected override void Loaded()
    {
        Accounts.RemoveAll(a => a == null || !PromptPay.TryNormalize(a.PromptPayId, out _, out PromptPayKind _, out _));
        if (DefaultAccount < 0) DefaultAccount = 0;
        if (TabletPort is < 1024 or > 65535) TabletPort = DefaultTabletPort;
    }

    public static Config Load() => Load<Config>();

    // Set when the accounts are known (any were set, in config or in the vault).
    public bool IsSet => Accounts.Count > 0 || Vault.IsLocked;
}
