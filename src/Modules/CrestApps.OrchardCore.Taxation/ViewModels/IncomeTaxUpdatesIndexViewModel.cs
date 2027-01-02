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
