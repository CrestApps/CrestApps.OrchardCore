using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The billing review card of Settings &gt; Invoicing.
/// </summary>
public class BillingReviewSettingsViewModel
{
    public string DefaultGroupingPolicy { get; set; }

    public int DefaultCutOffDays { get; set; }

    [BindNever]
    public List<SelectListItem> Policies { get; set; } = [];
}
