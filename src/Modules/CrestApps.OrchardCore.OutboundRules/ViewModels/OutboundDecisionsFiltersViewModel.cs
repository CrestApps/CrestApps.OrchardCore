using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// The filters of the list of decisions.
/// </summary>
public class OutboundDecisionsFiltersViewModel
{
    /// <summary>
    /// Gets or sets which decisions.
    /// </summary>
    public IReadOnlyList<SelectListItem> Kinds { get; set; } = [];

    /// <summary>
    /// Gets or sets the sources.
    /// </summary>
    public IReadOnlyList<SelectListItem> Sources { get; set; } = [];

    /// <summary>
    /// Gets or sets the periods.
    /// </summary>
    public IReadOnlyList<SelectListItem> Periods { get; set; } = [];
}
