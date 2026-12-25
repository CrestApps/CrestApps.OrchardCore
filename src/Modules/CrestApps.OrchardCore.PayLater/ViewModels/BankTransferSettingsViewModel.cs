namespace CrestApps.OrchardCore.PayLater.ViewModels;

/// <summary>
/// The Bank transfer settings editor.
/// </summary>
public class BankTransferSettingsViewModel
{
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets how customers pay: usually the store's bank account, so the AI tools only say whether it is set.
    /// </summary>
    [SensitiveValue]
    public string Instructions { get; set; }

    public int NetTermDays { get; set; }

    public bool RequireSignedIn { get; set; }

    public decimal? MaxOrderAmount { get; set; }
}

/// <summary>
/// The Cash on delivery settings editor.
/// </summary>
public class CashOnDeliverySettingsViewModel
{
    public bool Enabled { get; set; }

    public string Instructions { get; set; }

    public bool RequireSignedIn { get; set; }

    public decimal? MaxOrderAmount { get; set; }
}
