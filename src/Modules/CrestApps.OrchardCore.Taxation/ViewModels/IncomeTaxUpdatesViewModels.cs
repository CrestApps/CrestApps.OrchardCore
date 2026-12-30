using CrestApps.OrchardCore.Taxation.Core.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// The payroll tax updates page.
/// </summary>
public class IncomeTaxUpdatesIndexViewModel
{
    /// <summary>Gets or sets the rows.</summary>
    public AdminListContext<ShippedIncomeTaxRules> List { get; set; }
}

/// <summary>
/// The filter of the payroll tax updates list.
/// </summary>
public class IncomeTaxUpdatesFilterViewModel
{
    /// <summary>Gets or sets which jurisdictions to show.</summary>
    public IList<SelectListItem> Shows { get; set; } = [];
}

/// <summary>
/// A row of the payroll tax updates list.
/// </summary>
public class IncomeTaxUpdatesRowViewModel
{
    /// <summary>Gets or sets what ships.</summary>
    public ShippedIncomeTaxRules Set { get; set; }

    /// <summary>Gets or sets the jurisdiction's name, or <see langword="null"/> when it isn't known.</summary>
    public string Name { get; set; }
}

/// <summary>
/// What ships for a jurisdiction and year, before it is added.
/// </summary>
public class IncomeTaxUpdatesReviewViewModel
{
    /// <summary>Gets or sets what ships.</summary>
    [BindNever]
    public ShippedIncomeTaxRules Set { get; set; }
}
