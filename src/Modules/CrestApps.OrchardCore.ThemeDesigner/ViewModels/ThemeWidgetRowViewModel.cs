namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// What the row of a widget shows.
/// </summary>
public class ThemeWidgetRowViewModel
{
    /// <summary>
    /// Gets or sets the identifier of the profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the item.
    /// </summary>
    public string ItemId { get; set; }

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
    /// Gets or sets whether the site's layout has the zone, as far as is known.
    /// </summary>
    public bool HasZone { get; set; }

    /// <summary>
    /// Gets or sets the number of conditions that say when it shows.
    /// </summary>
    public int ConditionCount { get; set; }

    /// <summary>
    /// Gets or sets whether the user may change the widget.
    /// </summary>
    public bool CanManage { get; set; }
}
