using CrestApps.OrchardCore.Taxation.Core.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Taxation.ViewModels;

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
