using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The site's list of zones.
/// </summary>
public class ThemeZonesViewModel
{
    /// <summary>
    /// Gets or sets the zones, separated by commas.
    /// </summary>
    public string Zones { get; set; }

    /// <summary>
    /// Gets or sets the zones the site's layout renders, which don't have to be on the list.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> LayoutZones { get; set; } = [];

    /// <summary>
    /// Gets or sets the local address the page leads back to.
    /// </summary>
    [BindNever]
    public string ReturnUrl { get; set; }
}
