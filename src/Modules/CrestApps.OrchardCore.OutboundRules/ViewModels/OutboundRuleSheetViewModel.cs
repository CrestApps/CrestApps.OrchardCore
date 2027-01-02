using CrestApps.OrchardCore.OutboundRules.Core.Models;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// Every rule of a place on one page, for the lawyer who reviews them.
/// </summary>
public class OutboundRuleSheetViewModel
{
    /// <summary>
    /// Gets or sets the place's name.
    /// </summary>
    public string PlaceName { get; set; }

    /// <summary>
    /// Gets or sets the place's code.
    /// </summary>
    public string PlaceCode { get; set; }

    /// <summary>
    /// Gets or sets the rules.
    /// </summary>
    public IReadOnlyList<OutboundRuleEntry> Entries { get; set; } = [];
}
