using CrestApps.OrchardCore.Taxation.Core.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// The filter of the payroll tax updates list.
/// </summary>
public class IncomeTaxUpdatesFilterViewModel
{
    /// <summary>Gets or sets which jurisdictions to show.</summary>
    public IList<SelectListItem> Shows { get; set; } = [];
}
