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

    public AdminListContext<ThemeProfileItemRow> List { get; set; }
}
