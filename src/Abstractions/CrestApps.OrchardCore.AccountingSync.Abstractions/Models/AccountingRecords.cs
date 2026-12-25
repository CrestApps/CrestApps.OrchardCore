namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// A customer to find or create at the accounting package.
/// </summary>
public sealed class AccountingCustomer
{
    /// <summary>
    /// Gets or sets the site's party, such as <c>Account:{id}</c>.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the name the customer is found or created by.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the billing e-mail address.
    /// </summary>
    public string Email { get; set; }

    /// <summary>
    /// Gets or sets the currency the customer is billed in.
    /// </summary>
    public string Currency { get; set; }
}

/// <summary>
/// An item (a product or service) to find or create at the accounting package.
/// </summary>
public sealed class AccountingItem
{
    /// <summary>
    /// Gets or sets the site's product id, or <c>kind:{line kind}</c>.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the name the item is found or created by.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the item's code, when it has one.
    /// </summary>
    public string Sku { get; set; }
}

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

/// <summary>
/// A line of an <see cref="AccountingDocument"/>.
/// </summary>
public sealed class AccountingDocumentLine
{
    /// <summary>
    /// Gets or sets the site's line id.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the description.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the quantity.
    /// </summary>
    public decimal Quantity { get; set; }

    /// <summary>
    /// Gets or sets the price of one unit, after line discounts.
    /// </summary>
    public decimal UnitPrice { get; set; }

    /// <summary>
    /// Gets or sets the line's amount before tax.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the line's tax.
    /// </summary>
    public decimal TaxAmount { get; set; }

    /// <summary>
    /// Gets or sets the item's id at the package.
    /// </summary>
    public string ItemExternalId { get; set; }

    /// <summary>
    /// Gets or sets the tax code's id at the package, or <see langword="null"/> for the package's default.
    /// </summary>
    public string TaxCodeExternalId { get; set; }

    /// <summary>
    /// Gets or sets whether the line is prepaid revenue posted to the deferred revenue item.
    /// </summary>
    public bool Deferred { get; set; }

    /// <summary>
    /// Gets or sets the first day of the service the line bills.
    /// </summary>
    public DateOnly? ServiceStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the service the line bills.
    /// </summary>
    public DateOnly? ServiceEnd { get; set; }
}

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

/// <summary>
/// A payment the accounting package recorded, with the invoices it was applied to.
/// </summary>
public sealed class AccountingPayment
{
    /// <summary>
    /// Gets or sets the payment's id at the package.
    /// </summary>
    public string ExternalId { get; set; }

    /// <summary>
    /// Gets or sets the day the payment was received.
    /// </summary>
    public DateOnly? ReceivedDate { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets how the payment was made, as the package names it.
    /// </summary>
    public string Method { get; set; }

    /// <summary>
    /// Gets or sets the payment's reference at the package, such as a check number.
    /// </summary>
    public string Reference { get; set; }

    /// <summary>
    /// Gets or sets whether the payment was voided or deleted at the package. A voided payment is not recorded.
    /// </summary>
    public bool Voided { get; set; }

    /// <summary>
    /// Gets the invoices the payment was applied to.
    /// </summary>
    public IList<AccountingPaymentApplication> Applications { get; init; } = [];
}

/// <summary>
/// The share of a payment applied to one invoice.
/// </summary>
/// <param name="InvoiceExternalId">The invoice's id at the package.</param>
/// <param name="Amount">The amount applied.</param>
public sealed record AccountingPaymentApplication(string InvoiceExternalId, decimal Amount);

/// <summary>
/// A change an accounting webhook reports.
/// </summary>
/// <param name="Kind">What changed (<see cref="AccountingSyncConstants.ChangeKinds"/>).</param>
/// <param name="ExternalId">The id of the changed record at the package.</param>
/// <param name="ChangeId">What tells this change from another change of the record, such as the time it happened.</param>
public sealed record AccountingWebhookChange(string Kind, string ExternalId, string ChangeId)
{
    /// <summary>
    /// Gets when the package says the change happened, in UTC, or <see langword="null"/> when its webhook does not say.
    /// The webhook endpoint hands it to the provider webhook inbox, which refuses a replayed webhook older than its
    /// freshness window.
    /// </summary>
    public DateTime? OccurredUtc { get; init; }
}
