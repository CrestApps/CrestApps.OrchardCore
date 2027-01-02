namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// A journal entry to create at the accounting package: an amount moved from one account to another, such as prepaid
/// revenue released from deferred revenue to revenue.
/// </summary>
public sealed class AccountingJournal
{
    /// <summary>
    /// Gets or sets the site's key of the journal.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the key that makes creating the journal safe to send twice: the sync log entry's id.
    /// </summary>
    public string IdempotencyKey { get; set; }

    /// <summary>
    /// Gets or sets the day of the journal.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the amount.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the account at the package that is debited.
    /// </summary>
    public string DebitAccountExternalId { get; set; }

    /// <summary>
    /// Gets or sets the account at the package that is credited.
    /// </summary>
    public string CreditAccountExternalId { get; set; }

    /// <summary>
    /// Gets or sets the customer at the package the journal is about, when the package records one.
    /// </summary>
    public string CustomerExternalId { get; set; }

    /// <summary>
    /// Gets or sets what the journal is for, in words.
    /// </summary>
    public string Memo { get; set; }
}
