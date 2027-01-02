using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The invoice grouping card of an account's editor.
/// </summary>
public class AccountInvoiceGroupingViewModel
{
    public string InvoiceGroupingPolicy { get; set; }

    [BindNever]
    public List<SelectListItem> Policies { get; set; } = [];
}
