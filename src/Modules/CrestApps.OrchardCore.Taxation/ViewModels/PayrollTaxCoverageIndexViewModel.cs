using OrchardCore.Admin;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// The payroll tax coverage page.
/// </summary>
public class PayrollTaxCoverageIndexViewModel
{
    /// <summary>Gets or sets the year shown.</summary>
    public int Year { get; set; }

    /// <summary>Gets or sets the rows.</summary>
    public AdminListContext<PayrollTaxCoverage> List { get; set; }
}
