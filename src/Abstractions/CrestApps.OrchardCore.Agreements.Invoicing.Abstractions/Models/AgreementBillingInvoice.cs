namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// An invoice of an agreement, as last seen.
/// </summary>
public sealed class AgreementBillingInvoice
{
    /// <summary>
    /// Gets or sets the invoice.
    /// </summary>
    public string InvoiceId { get; set; }

    /// <summary>
    /// Gets or sets the invoice's number, once it is issued.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets whether it was issued, or handed to its approver.
    /// </summary>
    public bool IsHandled { get; set; }

    /// <summary>
    /// Gets or sets whether nothing more happens to it: it is paid, void, written off or deleted.
    /// </summary>
    public bool IsClosed { get; set; }

    /// <summary>
    /// Gets or sets whether it is overdue.
    /// </summary>
    public bool IsOverdue { get; set; }

    /// <summary>
    /// Gets or sets whether it is void and no revision took its place. What it billed isn't billed again unless someone asks.
    /// </summary>
    public bool IsVoid { get; set; }

    /// <summary>
    /// Gets or sets whether what it billed was let go after it was voided, and billed again.
    /// </summary>
    public bool IsReleased { get; set; }

    /// <summary>
    /// Gets or sets whether days on it are to be credited, but no credit note could be drafted yet.
    /// </summary>
    public bool AwaitsCredit { get; set; }

    /// <summary>
    /// Gets or sets where its automatic charge stands.
    /// </summary>
    public AgreementInvoiceChargeState ChargeState { get; set; }

    /// <summary>
    /// Gets or sets whether its charge is tried again on the next run: the last try to schedule it failed, or its payment
    /// reminders are paused.
    /// </summary>
    public bool RetriesCharge { get; set; }

    /// <summary>
    /// Gets or sets whether an automatic charge that is still scheduled on it is to be taken off for good: its payment was
    /// returned, or it is collected again after it was written off, so a person decides whether it is charged.
    /// </summary>
    public bool TakesChargeOff { get; set; }

    /// <summary>
    /// Gets or sets the ledger transactions whose automatic charge was taken off, to put back once it may be charged again.
    /// </summary>
    public List<string> StoppedTransactionIds { get; set; } = [];

    /// <summary>
    /// Gets or sets when it is sent to the customer next, in UTC: it isn't charged automatically now, and they don't have it
    /// yet. <see langword="null"/> when it isn't to be sent, or was tried often enough.
    /// </summary>
    public DateTime? SendOnUtc { get; set; }

    /// <summary>
    /// Gets or sets how often sending it was tried since it was to be sent.
    /// </summary>
    public int SendTries { get; set; }

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
