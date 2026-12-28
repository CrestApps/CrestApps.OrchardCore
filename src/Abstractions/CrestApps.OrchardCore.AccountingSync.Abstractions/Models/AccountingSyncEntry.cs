using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// One thing to send to the accounting package or to bring from it, and what came of it: an entry of the sync log, which
/// is also the leased work queue that sends it. An entry has a <see cref="Key"/> that names what it is about (an
/// invoice, a credit note, a payment check, a period of prepaid usage), and at most one entry has a key, so the
/// document is exported once. A completed entry is kept as the log.
/// </summary>
public sealed class AccountingSyncEntry : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// Gets or sets the key that names what the entry is about, unique among entries, such as
    /// <c>QuickBooksOnline:Invoice:{invoiceId}</c>.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the accounting provider the entry goes to or comes from.
    /// </summary>
    public string ProviderName { get; set; }

    /// <summary>
    /// Gets or sets whether the entry goes to the accounting package or comes from it.
    /// </summary>
    public AccountingSyncDirection Direction { get; set; }

    /// <summary>
    /// Gets or sets what the entry is about (<see cref="AccountingSyncConstants.EntryKinds"/>).
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the id of the site's record: the invoice or credit note, or, for a prepaid usage release, the agreement.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the number or name of the site's record, for the log.
    /// </summary>
    public string LocalNumber { get; set; }

    /// <summary>
    /// Gets or sets the customer the entry is about, as a party reference (<c>Kind:Id</c>), when it is about one.
    /// </summary>
    public string PartyId { get; set; }

    /// <summary>
    /// Gets or sets the id of the record at the accounting package: the exported document once it is created, or the
    /// payment or invoice a payment check is about.
    /// </summary>
    public string ExternalId { get; set; }

    /// <summary>
    /// Gets or sets, for a payment check, what <see cref="ExternalId"/> is at the accounting package
    /// (<see cref="AccountingSyncConstants.ChangeKinds"/>), and what told the sync of it.
    /// </summary>
    public string ExternalKind { get; set; }

    /// <summary>
    /// Gets or sets, for a payment check, what tells the change it checks from other changes of the same record.
    /// </summary>
    public string ChangeId { get; set; }

    /// <summary>
    /// Gets or sets the number the accounting package gave the record, when it gives one.
    /// </summary>
    public string ExternalNumber { get; set; }

    /// <summary>
    /// Gets or sets the amount the entry carries, in <see cref="Currency"/>: the document's total, the payments recorded,
    /// or the revenue to release.
    /// </summary>
    public decimal? Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency of <see cref="Amount"/>.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the first day of the period a prepaid usage release covers.
    /// </summary>
    public DateOnly? PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the period a prepaid usage release covers.
    /// </summary>
    public DateOnly? PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets, for a payment check, the site's invoices the payments it read are recorded on. A payment voided or
    /// deleted at the accounting package later may name no invoice any more, so they are found here.
    /// </summary>
    public IList<string> InvoiceIds { get; set; }

    /// <summary>
    /// Gets or sets, for the export of an invoice, the payments of the accounting package a payment issue was recorded
    /// for, as <c>{issue kind}:{payment id}</c>. Every check of the same payment finds it here, so it is reported once.
    /// </summary>
    public IList<string> ReportedPaymentIssues { get; set; }

    /// <summary>
    /// Gets or sets what the sync did, in words, such as how many payments it recorded.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets when the entry was queued (UTC).
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the entry was done (UTC).
    /// </summary>
    public DateTime? CompletedUtc { get; set; }

    /// <inheritdoc/>
    public LeasedWorkItemStatus Status { get; set; }

    /// <inheritdoc/>
    public string OwnerToken { get; set; }

    /// <inheritdoc/>
    public long FenceToken { get; set; }

    /// <inheritdoc/>
    public int AttemptCount { get; set; }

    /// <inheritdoc/>
    public DateTime NextAttemptUtc { get; set; }

    /// <inheritdoc/>
    public string LastError { get; set; }
}

/// <summary>
/// Whether a sync log entry goes to the accounting package or comes from it.
/// </summary>
public enum AccountingSyncDirection
{
    /// <summary>
    /// The entry sends a record of the site to the accounting package.
    /// </summary>
    Export,

    /// <summary>
    /// The entry brings a record of the accounting package to the site.
    /// </summary>
    Import,
}
