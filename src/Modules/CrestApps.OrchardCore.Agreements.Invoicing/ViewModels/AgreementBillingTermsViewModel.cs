using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Agreements.Invoicing.ViewModels;

/// <summary>
/// The billing terms of an agreement on its editor.
/// </summary>
public class AgreementBillingTermsViewModel
{
    /// <summary>
    /// Gets or sets how the agreement is collected, or nothing for the site's way.
    /// </summary>
    public AgreementCollectionMode? CollectionMode { get; set; }

    /// <summary>
    /// Gets or sets the first day billed, or nothing for the usual one.
    /// </summary>
    public DateOnly? BillFrom { get; set; }

    /// <summary>
    /// Gets or sets the way used when none is chosen.
    /// </summary>
    [BindNever]
    public AgreementCollectionMode DefaultCollectionMode { get; set; }

    /// <summary>
    /// Gets or sets whether something was billed, so the first day can't change.
    /// </summary>
    [BindNever]
    public bool IsBilled { get; set; }

    /// <summary>
    /// Gets or sets whether the user may change either: it takes the permission to issue invoices.
    /// </summary>
    [BindNever]
    public bool CanChange { get; set; }
}
