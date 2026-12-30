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

/// <summary>
/// A row of the payroll tax coverage list.
/// </summary>
public class PayrollTaxCoverageRowViewModel
{
    /// <summary>Gets or sets the jurisdiction's taxes.</summary>
    public PayrollTaxCoverage Coverage { get; set; }

    /// <summary>Gets or sets the jurisdiction's name, or <see langword="null"/> when it isn't known.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the documents the figures were read from.</summary>
    public IReadOnlyList<IncomeTaxSource> Sources { get; set; } = [];
}
