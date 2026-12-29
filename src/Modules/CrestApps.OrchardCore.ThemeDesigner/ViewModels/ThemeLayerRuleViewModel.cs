using Microsoft.AspNetCore.Routing;
using OrchardCore.Rules;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The conditions of a layer, and the controller that changes them.
/// </summary>
public class ThemeLayerRuleViewModel
{
    /// <summary>
    /// Gets or sets the conditions.
    /// </summary>
    public Rule Rule { get; set; }

    /// <summary>
    /// Gets or sets the route values of the controller, without its action.
    /// </summary>
    public RouteValueDictionary RouteValues { get; set; }
}
