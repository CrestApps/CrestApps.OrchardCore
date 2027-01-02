namespace CrestApps.OrchardCore.Banking.EftOrigination.Models;

/// <summary>
/// One payment to write to an EFT file.
/// </summary>
public sealed class EftFileCreateEntry
{
    /// <summary>
    /// Gets or sets the id of the record the payment belongs to, which its reference is given back under.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the money is collected from the other side instead of sent to it.
    /// </summary>
    public bool IsDebit { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it is a test entry without money.
    /// </summary>
    public bool IsPrenote { get; set; }

    /// <summary>
    /// Gets or sets the other side's bank account.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the other side's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the amount.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the day the money arrives.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets what the payment is for, from <see cref="BankPaymentPurposes"/> or one a module adds.
    /// </summary>
    public string Purpose { get; set; }
}
