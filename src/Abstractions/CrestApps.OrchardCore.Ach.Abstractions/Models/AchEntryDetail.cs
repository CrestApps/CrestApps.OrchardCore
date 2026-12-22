namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The entry detail record (type 6) of a PPD, CCD or WEB entry, with its addenda.
/// </summary>
public sealed class AchEntryDetail
{
    /// <summary>
    /// Gets or sets the transaction code (<see cref="AchTransactionCodes"/>).
    /// </summary>
    public string TransactionCode { get; set; }

    /// <summary>
    /// Gets or sets the first eight digits of the receiver's routing number.
    /// </summary>
    public string ReceivingDfi { get; set; }

    /// <summary>
    /// Gets or sets the check digit, the ninth digit of the receiver's routing number.
    /// </summary>
    public char CheckDigit { get; set; }

    /// <summary>
    /// Gets or sets the receiver's account number.
    /// </summary>
    public string AccountNumber { get; set; }

    /// <summary>
    /// Gets or sets the amount in cents.
    /// </summary>
    public long AmountCents { get; set; }

    /// <summary>
    /// Gets or sets the receiver's id at the originator.
    /// </summary>
    public string IndividualId { get; set; }

    /// <summary>
    /// Gets or sets the receiver's name.
    /// </summary>
    public string IndividualName { get; set; }

    /// <summary>
    /// Gets or sets the discretionary data, the payment type of a WEB entry.
    /// </summary>
    public string DiscretionaryData { get; set; }

    /// <summary>
    /// Gets or sets the trace number.
    /// </summary>
    public string TraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the addenda records (type 7) that follow the entry; the addenda record indicator is 1 when there
    /// is one.
    /// </summary>
    public IList<AchAddenda> Addenda { get; set; } = [];

    /// <summary>
    /// Gets the receiver's routing number, nine digits.
    /// </summary>
    public string RoutingNumber
        => ReceivingDfi + CheckDigit;
}
