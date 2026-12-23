using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Indexes;

/// <summary>
/// The columns bank debits are found by.
/// </summary>
public sealed class BankDebitIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the idempotency key.
    /// </summary>
    public string IdempotencyKey { get; set; }

    /// <summary>
    /// Gets or sets the kind of the record it pays.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the record it pays.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets the payer's name.
    /// </summary>
    public string PayerName { get; set; }

    /// <summary>
    /// Gets or sets what it pays, in words.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the bank account.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the payment authorization.
    /// </summary>
    public string AuthorizationId { get; set; }

    /// <summary>
    /// Gets or sets the bank file it is in now.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the trace number it has now.
    /// </summary>
    public string TraceNumber { get; set; }

    /// <summary>
    /// Gets or sets the reason it ended without the money, when the bank returned it.
    /// </summary>
    public string ReturnFailure { get; set; }

    /// <summary>
    /// Gets or sets the number of the day something is due: the first day it may go in a file, the day the money moves, or
    /// the day the clearing time is over.
    /// </summary>
    public int DueDay { get; set; }

    /// <summary>
    /// Gets or sets whether a person must look at it.
    /// </summary>
    public bool NeedsReview { get; set; }

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
