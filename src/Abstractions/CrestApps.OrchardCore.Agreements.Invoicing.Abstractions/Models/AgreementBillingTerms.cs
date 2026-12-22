namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// The billing terms of an agreement, kept in its <c>Properties</c> under this type's name, so recipes, deployments,
/// amendments, copies and renewals of the agreement carry them.
/// </summary>
public sealed class AgreementBillingTerms
{
    /// <summary>
    /// Gets or sets how its invoices are collected; <see langword="null"/> for the site's default, as it was when billing
    /// of the agreement started.
    /// </summary>
    public AgreementCollectionMode? CollectionMode { get; set; }

    /// <summary>
    /// Gets or sets the first day whose charges are billed; <see langword="null"/> for the start of a new agreement, or
    /// the day billing was turned on for one that was here before. Once something is billed, it no longer changes anything.
    /// </summary>
    public DateOnly? BillFrom { get; set; }
}
