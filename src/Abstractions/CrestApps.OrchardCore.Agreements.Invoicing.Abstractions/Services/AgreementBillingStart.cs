using CrestApps.OrchardCore.Agreements.Invoicing.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// How the billing of an agreement starts.
/// </summary>
public sealed class AgreementBillingStart
{
    /// <summary>
    /// Gets or sets how its invoices are collected; <see langword="null"/> for the agreement's own terms, or the site's
    /// default when they don't say. It wins over the agreement's own terms, which are changed to it.
    /// </summary>
    public AgreementCollectionMode? CollectionMode { get; set; }

    /// <summary>
    /// Gets or sets the first day whose charges are billed; <see langword="null"/> for the agreement's start. The
    /// agreement's own terms win over it, and it changes nothing once something was billed.
    /// </summary>
    public DateOnly? BillFrom { get; set; }
}
