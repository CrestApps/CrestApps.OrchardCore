namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// One entry of a batch: a credit to, or a debit of, the receiver's account.
/// </summary>
public sealed class AchEntryRequest
{
    /// <summary>
    /// Gets or sets the key the caller knows the entry by, such as a disbursement id; the result gives the trace
    /// number of each key. No two entries of a file may share one.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the entry takes money from the receiver's account rather than sends it.
    /// </summary>
    public bool IsDebit { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the entry is a zero-amount test of the account (a prenote); its amount
    /// is written as zero.
    /// </summary>
    public bool IsPrenote { get; set; }

    /// <summary>
    /// Gets or sets the kind of the receiver's account.
    /// </summary>
    public AchAccountType AccountType { get; set; }

    /// <summary>
    /// Gets or sets the receiver's routing number, nine digits.
    /// </summary>
    public string RoutingNumber { get; set; }

    /// <summary>
    /// Gets or sets the receiver's account number, <see cref="AchFormat.MaxAccountNumberLength"/> characters at most.
    /// </summary>
    public string AccountNumber { get; set; }

    /// <summary>
    /// Gets or sets the amount in cents.
    /// </summary>
    public long AmountCents { get; set; }

    /// <summary>
    /// Gets or sets the receiver's id at the originator, fifteen characters at most.
    /// </summary>
    public string IndividualId { get; set; }

    /// <summary>
    /// Gets or sets the receiver's name, twenty-two characters at most.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the entry's discretionary data, two characters at most: for a WEB entry its payment type
    /// (<see cref="AchWebPaymentTypes"/>); usually empty otherwise.
    /// </summary>
    public string DiscretionaryData { get; set; }

    /// <summary>
    /// Gets or sets the payment related information of one addenda record, eighty characters at most, such as an
    /// invoice number, or <see langword="null"/> for no addenda.
    /// </summary>
    public string PaymentRelatedInformation { get; set; }
}
