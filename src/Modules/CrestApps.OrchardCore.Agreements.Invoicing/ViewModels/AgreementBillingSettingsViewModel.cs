using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Agreements.Invoicing.ViewModels;

/// <summary>
/// The agreement billing settings form.
/// </summary>
public class AgreementBillingSettingsViewModel
{
    /// <summary>
    /// Gets or sets how an agreement that doesn't say is collected.
    /// </summary>
    public AgreementCollectionMode DefaultCollectionMode { get; set; }

    /// <summary>
    /// Gets or sets the payment term of the invoices.
    /// </summary>
    public string PaymentTermId { get; set; }

    /// <summary>
    /// Gets or sets whether invoices collected by hand are sent.
    /// </summary>
    public bool SendInvoices { get; set; }

    /// <summary>
    /// Gets or sets whether days that no longer run are credited.
    /// </summary>
    public bool CreditUnusedDays { get; set; }

    /// <summary>
    /// Gets or sets the payment terms.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> PaymentTerms { get; set; } = [];
}
