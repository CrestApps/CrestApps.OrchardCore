using OrchardCore.Admin;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// The filters of the payroll tax coverage list.
/// </summary>
public class PayrollTaxCoverageFilterViewModel
{
    /// <summary>Gets or sets the years to choose from.</summary>
    public IList<SelectListItem> Years { get; set; } = [];

    /// <summary>Gets or sets which jurisdictions to show.</summary>
    public IList<SelectListItem> Shows { get; set; } = [];
}
