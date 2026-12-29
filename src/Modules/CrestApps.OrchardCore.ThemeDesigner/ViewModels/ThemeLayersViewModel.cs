using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Admin;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The page with the layers of a profile, and the zones with its widgets.
/// </summary>
public class ThemeLayersViewModel
{
    /// <summary>
    /// Gets or sets the profile.
    /// </summary>
    public ThemeProfileSummary Profile { get; set; }

    /// <summary>
    /// Gets or sets the zones, with the widgets in each.
    /// </summary>
    public IReadOnlyList<ThemeLayersZoneViewModel> Zones { get; set; } = [];

    /// <summary>
    /// Gets or sets the types of widget the user may add.
    /// </summary>
    public IReadOnlyList<ContentTypeDefinition> WidgetTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the layers.
    /// </summary>
    public AdminListContext<ThemeProfileItemRow> Layers { get; set; }

    /// <summary>
    /// Gets or sets whether the profile has layers.
    /// </summary>
    public bool HasLayers { get; set; }

    /// <summary>
    /// Gets or sets the number of widgets that can't be read, so nobody knows their zone.
    /// </summary>
    public int UnreadableCount { get; set; }

    /// <summary>
    /// Gets or sets the number of widgets in the site's own layers, which show with every profile.
    /// </summary>
    public int SiteWidgetCount { get; set; }

    /// <summary>
    /// Gets or sets whether the site has Orchard Core's page of those widgets.
    /// </summary>
    public bool HasSiteLayersPage { get; set; }
}

/// <summary>
/// A zone, with its widgets in their order.
/// </summary>
/// <param name="Name">The name of the zone.</param>
/// <param name="Widgets">The widgets.</param>
/// <param name="NextPosition">The position of a widget that is added at the end.</param>
public sealed record ThemeLayersZoneViewModel(string Name, IReadOnlyList<ThemeLayersWidgetViewModel> Widgets, double NextPosition);

/// <summary>
/// A widget in a zone.
/// </summary>
/// <param name="ItemId">The identifier of the widget.</param>
/// <param name="LayerId">The identifier of its layer.</param>
/// <param name="Row">What is shown of it.</param>
public sealed record ThemeLayersWidgetViewModel(string ItemId, string LayerId, IShape Row);
