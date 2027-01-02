using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// The filters of the list of rules.
/// </summary>
public class OutboundRulesFiltersViewModel
{
    /// <summary>
    /// Gets or sets the places.
    /// </summary>
    public IReadOnlyList<SelectListItem> Places { get; set; } = [];

    /// <summary>
    /// Gets or sets the topics.
    /// </summary>
    public IReadOnlyList<SelectListItem> Families { get; set; } = [];

    /// <summary>
    /// Gets or sets the review states.
    /// </summary>
    public IReadOnlyList<SelectListItem> Statuses { get; set; } = [];
}
