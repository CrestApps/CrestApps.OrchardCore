namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// An entry to write to a bank file.
/// </summary>
public sealed class AchFileCreateEntry
{
    /// <summary>
    /// Gets or sets the id of the record the entry belongs to, such as a payment. A record is in one file only, unless
    /// that file was rejected, so a second attempt has an id of its own.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the id of the bank account on the other side.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the entry collects money instead of sending it.
    /// </summary>
    public bool IsDebit { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the entry is a zero-amount test entry.
    /// </summary>
    public bool IsPrenote { get; set; }

    /// <summary>
    /// Gets or sets the amount, in United States dollars.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the name of the person or business on the other side.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the id the business knows them by.
    /// </summary>
    public string IndividualId { get; set; }

    /// <summary>
    /// Gets or sets the two characters of discretionary data, such as the payment type of a WEB entry.
    /// </summary>
    public string DiscretionaryData { get; set; }

    /// <summary>
    /// Gets or sets the text of a payment addenda (type 05), or <see langword="null"/>.
    /// </summary>
    public string PaymentRelatedInformation { get; set; }
}
