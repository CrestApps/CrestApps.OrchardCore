using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// The filters above the contacts of a checked campaign.
/// </summary>
public class OutboundPreviewFiltersViewModel
{
    /// <summary>
    /// Gets or sets the reasons.
    /// </summary>
    public IReadOnlyList<SelectListItem> Reasons { get; set; } = [];
}
