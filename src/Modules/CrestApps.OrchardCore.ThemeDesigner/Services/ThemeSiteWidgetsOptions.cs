namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What the pages of the widgets and layers know about the site.
/// </summary>
public sealed class ThemeSiteWidgetsOptions
{
    /// <summary>
    /// Gets or sets whether Orchard Core's Layers feature is on, whose page manages the widgets the site has of its own.
    /// </summary>
    public bool HasSiteWidgetsPage { get; set; }
}
