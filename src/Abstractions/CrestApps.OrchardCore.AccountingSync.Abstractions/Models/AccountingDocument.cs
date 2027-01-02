namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// An invoice or a credit note to create at the accounting package, with every id already mapped to the package's own.
/// </summary>
public sealed class AccountingDocument
{
    /// <summary>
    /// Gets or sets whether it is an invoice or a credit note (<see cref="AccountingSyncConstants.EntryKinds"/>).
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the site's document id.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the document's number, which the package keeps as its own document number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the key that makes creating the document at the package safe to send twice: the sync log entry's id.
    /// </summary>
    public string IdempotencyKey { get; set; }

    /// <summary>
    /// Gets or sets the customer's id at the package.
    /// </summary>
    public string CustomerExternalId { get; set; }

    /// <summary>
    /// Gets or sets, for a credit note, the id at the package of the invoice it credits.
    /// </summary>
    public string RelatedExternalId { get; set; }

    /// <summary>
    /// Gets or sets the day the document was issued.
    /// </summary>
    public DateOnly IssueDate { get; set; }

    /// <summary>
    /// Gets or sets the day the invoice is due.
    /// </summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the total of tax.
    /// </summary>
    public decimal TaxTotal { get; set; }

    /// <summary>
    /// Gets or sets the total.
    /// </summary>
    public decimal Total { get; set; }

    /// <summary>
    /// Gets or sets the memo the package shows, such as the document's reference.
    /// </summary>
    public string Memo { get; set; }

    /// <summary>
    /// Gets the lines.
    /// </summary>
    public IList<AccountingDocumentLine> Lines { get; init; } = [];
}
