namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// Something the observers of agreement billing are told. It is saved with what it tells of and removed once it is told.
/// </summary>
public sealed class AgreementBillingNotice
{
    /// <summary>
    /// Gets or sets its id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets what it tells.
    /// </summary>
    public AgreementBillingNoticeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the invoice it is about, or <see langword="null"/>.
    /// </summary>
    public string InvoiceId { get; set; }
}
