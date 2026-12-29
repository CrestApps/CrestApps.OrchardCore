using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The items of a profile.
/// </summary>
public class ThemeProfileItemsViewModel
{
    public ThemeProfileSummary Profile { get; set; }

    public string Search { get; set; }

    public string Kind { get; set; }

    public ThemeProfileItemShow Show { get; set; }

    /// <summary>
    /// Gets or sets the kinds the 'Add' dialog offers.
    /// </summary>
    public IReadOnlyList<ThemeProfileItemSource> Sources { get; set; } = [];

    /// <summary>
    /// Gets or sets the number of widgets the site has of its own, which show with every profile and aren't on the list.
    /// </summary>
    public int SiteWidgetCount { get; set; }

    /// <summary>
    /// Gets or sets whether the site has Orchard Core's page of those widgets.
    /// </summary>
    public bool HasSiteWidgetsPage { get; set; }

    /// <summary>
    /// Gets or sets the address of the list with its filters and page, or <see langword="null"/> when it has none.
    /// </summary>
    public string ReturnUrl { get; set; }

    public AdminListContext<ThemeProfileItemRow> List { get; set; }
}
