using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Psa.ViewModels;

public class PsaSettingsViewModel
{
    public PayFrequency TimeApprovalPeriod { get; set; }
}

/// <summary>
/// The Billing card of Settings > PSA.
/// </summary>
public class PsaBillingSettingsViewModel
{
    public string DefaultGroupingPolicy { get; set; }

    [BindNever]
    public IList<SelectListItem> Policies { get; set; } = [];
}
