using CrestApps.OrchardCore.Taxation.Core.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// What ships for a jurisdiction and year, before it is added.
/// </summary>
public class IncomeTaxUpdatesReviewViewModel
{
    /// <summary>Gets or sets what ships.</summary>
    [BindNever]
    public ShippedIncomeTaxRules Set { get; set; }

    /// <summary>
    /// Gets or sets the jurisdiction's name.
    /// </summary>
    [BindNever]
    public string Name { get; set; }
}
