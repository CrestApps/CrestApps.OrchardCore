using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// The search and filter of Commerce › Serial Numbers.
/// </summary>
public class TrackedUnitIndexOptions
{
    /// <summary>
    /// Gets or sets the start of a serial or lot number to find.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the units shown: <c>InStock</c>, <c>Issued</c>, or empty for every one.
    /// </summary>
    public string Show { get; set; }

    [BindNever]
    public List<SelectListItem> Filters { get; set; } = [];
}
