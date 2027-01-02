namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// Why an invoice must not be chased.
/// </summary>
public enum ChaseBlock
{
    /// <summary>
    /// It was never issued: a draft, or waiting for approval.
    /// </summary>
    NotIssued,

    /// <summary>
    /// It was voided.
    /// </summary>
    Void,

    /// <summary>
    /// It was written off.
    /// </summary>
    WrittenOff,

    /// <summary>
    /// Nothing is owed on it any more.
    /// </summary>
    Settled,

    /// <summary>
    /// Nothing of it is due yet, or every part due so far was paid.
    /// </summary>
    NotLate,

    /// <summary>
    /// It is late, but by fewer days than the company waits before it asks.
    /// </summary>
    TooSoon,

    /// <summary>
    /// The customer disputes it.
    /// </summary>
    Disputed,

    /// <summary>
    /// Reminders are paused for this invoice.
    /// </summary>
    InvoicePaused,

    /// <summary>
    /// Reminders are paused for everything the account owes.
    /// </summary>
    AccountPaused,

    /// <summary>
    /// The billing contact asked not to be written to.
    /// </summary>
    ContactOptedOut,

    /// <summary>
    /// The account has an unused credit that covers it.
    /// </summary>
    CoveredByCredit,

    /// <summary>
    /// A credit note for all of it was drafted and not issued yet.
    /// </summary>
    CreditNoteDrafted,
}
