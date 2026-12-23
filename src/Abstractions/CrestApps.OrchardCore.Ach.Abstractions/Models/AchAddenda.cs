namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// An addenda record (type 7). The writer writes payment related information (type 05); the reader keeps every
/// addenda it reads, returns (type 99) and notifications of change (type 98) included, as their record.
/// </summary>
public sealed class AchAddenda
{
    /// <summary>
    /// The addenda type of payment related information.
    /// </summary>
    public const string PaymentRelatedType = "05";

    /// <summary>
    /// The addenda type of a notification of change.
    /// </summary>
    public const string ChangeType = "98";

    /// <summary>
    /// The addenda type of a return.
    /// </summary>
    public const string ReturnType = "99";

    /// <summary>
    /// Gets or sets the addenda type code.
    /// </summary>
    public string TypeCode { get; set; } = PaymentRelatedType;

    /// <summary>
    /// Gets or sets the payment related information of a type 05 addenda, eighty characters at most.
    /// </summary>
    public string PaymentRelatedInformation { get; set; }

    /// <summary>
    /// Gets or sets the number of the addenda for its entry, from 1.
    /// </summary>
    public int SequenceNumber { get; set; } = 1;

    /// <summary>
    /// Gets or sets the last seven digits of the trace number of the entry the addenda belongs to.
    /// </summary>
    public string EntryDetailSequenceNumber { get; set; }

    /// <summary>
    /// Gets or sets the record as read, for an addenda that is not of type 05; <see langword="null"/> otherwise.
    /// </summary>
    public string Record { get; set; }
}
