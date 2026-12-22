using CrestApps.OrchardCore.Agreements.Invoicing.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// How the billing of an agreement starts. The terms written on the agreement come first; this fills in what they leave
/// out, and nothing once billing has started.
/// </summary>
public sealed class AgreementBillingStart
{
    /// <summary>
    /// Gets or sets how its invoices are collected; <see langword="null"/> for the site's default.
    /// </summary>
    public AgreementCollectionMode? CollectionMode { get; set; }

    /// <summary>
    /// Gets or sets the first day whose charges are billed; <see langword="null"/> for the agreement's start.
    /// </summary>
    public DateOnly? BillFrom { get; set; }
}
