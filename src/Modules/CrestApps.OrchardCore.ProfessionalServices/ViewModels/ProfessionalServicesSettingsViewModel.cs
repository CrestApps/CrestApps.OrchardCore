using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.ProfessionalServices.ViewModels;

public class ProfessionalServicesSettingsViewModel
{
    public PayFrequency TimeApprovalPeriod { get; set; }
}

/// <summary>
/// The Billing card of Settings > Professional services.
/// </summary>
public class ProfessionalServicesBillingSettingsViewModel
{
    public string DefaultGroupingPolicy { get; set; }

    [BindNever]
    public IList<SelectListItem> Policies { get; set; } = [];
}
