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
    /// Gets or sets whether the last try to schedule its charge failed, so it is tried again on the next run.
    /// </summary>
    public bool RetriesCharge { get; set; }

    /// <summary>
    /// Gets or sets whether its automatic charge stays although the agreement is now collected by hand: it bills the account
    /// the agreement had before, which it was collected from automatically.
    /// </summary>
    public bool KeepsCharge { get; set; }

    /// <summary>
    /// Gets or sets the ledger transactions whose automatic charge was taken off, to put back once it may be charged again.
    /// </summary>
    public List<string> StoppedTransactionIds { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
