using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The fields of a widget of a profile, besides its content.
/// </summary>
public class ThemeWidgetEditViewModel
{
    /// <summary>
    /// Gets or sets the content type.
    /// </summary>
    public string WidgetType { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the content.
    /// </summary>
    public string WidgetId { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the widget is for.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the name of the layer.
    /// </summary>
    public string Layer { get; set; }

    /// <summary>
    /// Gets or sets the zone.
    /// </summary>
    public string Zone { get; set; }

    /// <summary>
    /// Gets or sets the order in the zone, or <see langword="null"/> to put the widget last.
    /// </summary>
    public double? Position { get; set; }

    /// <summary>
    /// Gets or sets whether the name renders as a heading.
    /// </summary>
    public bool ShowName { get; set; }

    /// <summary>
    /// Gets or sets whether the widget is being added.
    /// </summary>
    [BindNever]
    public bool IsNew { get; set; }

    /// <summary>
    /// Gets or sets whether the person may not edit content of the type, so the page doesn't show it.
    /// </summary>
    [BindNever]
    public bool IsForbidden { get; set; }

    /// <summary>
    /// Gets or sets what a person calls the content type.
    /// </summary>
    [BindNever]
    public string TypeName { get; set; }

    /// <summary>
    /// Gets or sets the names of the site's layers.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> Layers { get; set; } = [];

    /// <summary>
    /// Gets or sets the zones the layout of the profile shows.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> Zones { get; set; } = [];

    /// <summary>
    /// Gets or sets the zones on the site's list that the layout of the profile doesn't show.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> ZonesNotShown { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the layout of the profile shows the zone the widget is in, as far as is known.
    /// </summary>
    [BindNever]
    public bool IsZoneShown { get; set; } = true;

    /// <summary>
    /// Gets or sets whether the starter design of the profile has a footer of its own, and a setting to show the widgets in
    /// the Footer zone too.
    /// </summary>
    [BindNever]
    public bool LeavesOutFooterWidgets { get; set; }
}
