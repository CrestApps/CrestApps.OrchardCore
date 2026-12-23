using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// One entry of a bank file, found again by its trace number when the bank returns it. It never holds a full account
/// number.
/// </summary>
public sealed class AchOriginatedEntry : CatalogItem
{
    /// <summary>
    /// Gets or sets the id of the file the entry is in, or <see langword="null"/> for one sent before the files were
    /// recorded.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the id of the originator profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the kind of record the entry belongs to.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the entry belongs to, such as a payment.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the kind of source whose access rules decide who may see the entry, or <see langword="null"/>.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the access scope within the source kind, or <see langword="null"/>.
    /// </summary>
    public string AccessScope { get; set; }

    /// <summary>
    /// Gets or sets the trace number, which the bank repeats on a return.
    /// </summary>
    public string TraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the standard entry class, such as PPD.
    /// </summary>
    public string SecCode { get; set; }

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
    /// Gets or sets the id of the bank account the entry went to.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the routing number the entry went to, or <see langword="null"/> when it is not known.
    /// </summary>
    public string RoutingNumber { get; set; }

    /// <summary>
    /// Gets or sets the last digits of the account number the entry went to.
    /// </summary>
    public string AccountNumberLastFour { get; set; }

    /// <summary>
    /// Gets or sets the day the entry should settle.
    /// </summary>
    public DateOnly? EffectiveDate { get; set; }

    /// <summary>
    /// Gets or sets when the entry was written to its file.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the entry's file was rejected, so the entry never moved money.
    /// </summary>
    public bool IsRejected { get; set; }

    /// <summary>
    /// Gets or sets the code the bank returned the entry with, or <see langword="null"/>.
    /// </summary>
    public string ReturnCode { get; set; }

    /// <summary>
    /// Gets or sets when the return was recorded.
    /// </summary>
    public DateTime? ReturnedUtc { get; set; }
}
