using OrchardCore.Rules;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// One of the site's layers, with what uses it.
/// </summary>
public sealed class ThemeLayer
{
    /// <summary>
    /// Gets or sets the name, by which widgets refer to it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the layer is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the conditions that must all be met for the widgets of the layer to show, without any they never do. It
    /// is <see langword="null"/> when they can't be read, because a feature that brings one of them is off.
    /// </summary>
    public Rule Rule { get; set; }

    /// <summary>
    /// Gets or sets the profiles with widgets in the layer.
    /// </summary>
    public IReadOnlyList<ThemeLayerProfile> Profiles { get; set; } = [];

    /// <summary>
    /// Gets or sets how many of the site's own widgets, which show with every profile, are in the layer.
    /// </summary>
    public int SiteWidgetCount { get; set; }
}
