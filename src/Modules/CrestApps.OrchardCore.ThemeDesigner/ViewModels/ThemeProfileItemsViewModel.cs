using CrestApps.OrchardCore.ThemeDesigner.Models;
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
    /// Gets or sets the number of widgets the site has of its own, which every profile can show and aren't on the list.
    /// </summary>
    public int SiteWidgetCount { get; set; }

    /// <summary>
    /// Gets or sets the zones of those widgets that the layout of this profile doesn't show.
    /// </summary>
    public IReadOnlyList<string> SiteWidgetZonesNotShown { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the starter design of the profile has a setting that shows the widgets in the Footer zone.
    /// </summary>
    public bool LeavesOutFooterWidgets { get; set; }

    /// <summary>
    /// Gets or sets whether the site has Orchard Core's page of those widgets.
    /// </summary>
    public bool HasSiteWidgetsPage { get; set; }

    /// <summary>
    /// Gets or sets the address of the list with its filters and page, or <see langword="null"/> when it has none.
    /// </summary>
    public string ReturnUrl { get; set; }

    public AdminListContext<ThemeProfileItemRow> List { get; set; }

    /// <summary>
    /// Gets or sets the designs that can be applied to the profile, or none for a user who can't add all they consist of.
    /// </summary>
    public IReadOnlyList<ThemeStarterDesign> StarterDesigns { get; set; } = [];

    /// <summary>
    /// Gets or sets the name of the design the profile was made from, or <see langword="null"/> when that isn't offered.
    /// </summary>
    public string AppliedDesignName { get; set; }
}
