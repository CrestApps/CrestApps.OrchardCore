using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.ProfessionalServices.ViewModels;

/// <summary>
/// The Billing card of Settings > Professional services.
/// </summary>
public class ProfessionalServicesBillingSettingsViewModel
{
    public string DefaultGroupingPolicy { get; set; }

    [BindNever]
    public IList<SelectListItem> Policies { get; set; } = [];
}
