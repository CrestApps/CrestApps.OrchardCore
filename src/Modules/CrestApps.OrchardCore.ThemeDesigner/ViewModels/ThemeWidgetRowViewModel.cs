namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// What the row of a widget shows.
/// </summary>
public class ThemeWidgetRowViewModel
{
    /// <summary>
    /// Gets or sets whether the widget can be read.
    /// </summary>
    public bool IsReadable { get; set; }

    /// <summary>
    /// Gets or sets what a person calls the type of widget.
    /// </summary>
    public string WidgetType { get; set; }

    /// <summary>
    /// Gets or sets whether the site still has the type of widget.
    /// </summary>
    public bool HasType { get; set; }

    /// <summary>
    /// Gets or sets the zone.
    /// </summary>
    public string Zone { get; set; }

    /// <summary>
    /// Gets or sets the order in the zone.
    /// </summary>
    public double Position { get; set; }

    /// <summary>
    /// Gets or sets whether the layout of the profile shows the zone, as far as is known.
    /// </summary>
    public bool IsZoneShown { get; set; }

    /// <summary>
    /// Gets or sets the name of the layer.
    /// </summary>
    public string Layer { get; set; }

    /// <summary>
    /// Gets or sets whether the site has the layer.
    /// </summary>
    public bool HasLayer { get; set; }
}
