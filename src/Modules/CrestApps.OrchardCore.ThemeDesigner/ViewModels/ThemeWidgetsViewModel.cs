using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The page with the zones of the layout and the widgets of a profile in them.
/// </summary>
public class ThemeWidgetsViewModel
{
    /// <summary>
    /// Gets or sets the profile.
    /// </summary>
    public ThemeProfileSummary Profile { get; set; }

    /// <summary>
    /// Gets or sets the zones, with the widgets in each.
    /// </summary>
    public IReadOnlyList<ThemeWidgetsZoneViewModel> Zones { get; set; } = [];

    /// <summary>
    /// Gets or sets the types of widget the user may add.
    /// </summary>
    public IReadOnlyList<ContentTypeDefinition> WidgetTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the site has layers.
    /// </summary>
    public bool HasLayers { get; set; }

    /// <summary>
    /// Gets or sets the number of widgets that can't be read, so nobody knows their zone.
    /// </summary>
    public int UnreadableCount { get; set; }

    /// <summary>
    /// Gets or sets the number of widgets the site has of its own, which show with every profile.
    /// </summary>
    public int SiteWidgetCount { get; set; }

    /// <summary>
    /// Gets or sets whether the site has Orchard Core's page of those widgets.
    /// </summary>
    public bool HasSiteWidgetsPage { get; set; }
}

/// <summary>
/// A zone, with its widgets in their order.
/// </summary>
/// <param name="Name">The name of the zone.</param>
/// <param name="Widgets">The widgets.</param>
/// <param name="NextPosition">The position of a widget that is added at the end.</param>
public sealed record ThemeWidgetsZoneViewModel(string Name, IReadOnlyList<ThemeWidgetsWidgetViewModel> Widgets, double NextPosition);

/// <summary>
/// A widget in a zone.
/// </summary>
/// <param name="ItemId">The identifier of the widget.</param>
/// <param name="Row">What is shown of it.</param>
public sealed record ThemeWidgetsWidgetViewModel(string ItemId, IShape Row);
