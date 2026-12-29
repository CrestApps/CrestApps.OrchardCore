namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// What the site has besides the widgets of its profiles.
/// </summary>
public sealed class ThemeWidgetOptions
{
    /// <summary>
    /// Gets or sets whether Orchard Core's Layers feature is on, whose widgets show with every profile.
    /// </summary>
    public bool HasLayers { get; set; }
}
