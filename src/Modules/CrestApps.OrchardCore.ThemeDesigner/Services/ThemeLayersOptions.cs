namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What the pages of the layers of a profile know about the site.
/// </summary>
public sealed class ThemeLayersOptions
{
    /// <summary>
    /// Gets or sets whether Orchard Core's Layers feature is on, whose page manages the widgets of the site's own layers.
    /// </summary>
    public bool HasSiteLayersPage { get; set; }
}
