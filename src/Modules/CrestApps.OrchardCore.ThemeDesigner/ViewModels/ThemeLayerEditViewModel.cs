using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The page of a layer.
/// </summary>
public class ThemeLayerEditViewModel
{
    /// <summary>
    /// Gets or sets the name. It is only read when the layer is added.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the layer is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the layer, or <see langword="null"/> when it is being added.
    /// </summary>
    [BindNever]
    public ThemeLayer Layer { get; set; }

    /// <summary>
    /// Gets or sets the route values of the controller that changes the conditions, without its action.
    /// </summary>
    [BindNever]
    public RouteValueDictionary RouteValues { get; set; }

    /// <summary>
    /// Gets or sets whether the site has Orchard Core's page of the widgets it has of its own.
    /// </summary>
    [BindNever]
    public bool HasSiteWidgetsPage { get; set; }

    /// <summary>
    /// Gets or sets the local address the page leads back to.
    /// </summary>
    [BindNever]
    public string ReturnUrl { get; set; }
}
