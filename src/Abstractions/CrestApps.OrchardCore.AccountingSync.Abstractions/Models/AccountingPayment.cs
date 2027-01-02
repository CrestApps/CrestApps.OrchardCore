namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// A payment the accounting package recorded, with the invoices it was applied to.
/// </summary>
public sealed class AccountingPayment
{
    /// <summary>
    /// Gets or sets the payment's id at the package.
    /// </summary>
    public string ExternalId { get; set; }

    /// <summary>
    /// Gets or sets the day the payment was received.
    /// </summary>
    public DateOnly? ReceivedDate { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets how the payment was made, as the package names it.
    /// </summary>
    public string Method { get; set; }

    /// <summary>
    /// Gets or sets the payment's reference at the package, such as a check number.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets whether the payment was voided or deleted at the package. A voided payment is not recorded.
    /// </summary>
    public bool Voided { get; set; }

    /// <summary>
    /// Gets the invoices the payment was applied to.
    /// </summary>
    public IList<AccountingPaymentApplication> Applications { get; init; } = [];
}
