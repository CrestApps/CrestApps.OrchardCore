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
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
