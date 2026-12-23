namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// How the site bills agreements.
/// </summary>
public sealed class AgreementBillingSettings
{
    /// <summary>
    /// Gets or sets how a new agreement that doesn't say is collected.
    /// </summary>
    public AgreementCollectionMode DefaultCollectionMode { get; set; }

    /// <summary>
    /// Gets or sets the payment term of the invoices, or <see langword="null"/> for Invoicing's default.
    /// </summary>
    public string PaymentTermId { get; set; }

    /// <summary>
    /// Gets or sets whether the invoices of agreements collected by hand are e-mailed once issued.
    /// </summary>
    public bool SendInvoices { get; set; }

    /// <summary>
    /// Gets or sets whether days that were billed but no longer run, such as after a cancellation, are credited on a draft
    /// credit note.
    /// </summary>
    public bool CreditUnusedDays { get; set; } = true;
}
