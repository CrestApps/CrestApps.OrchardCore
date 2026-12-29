using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The versions of an item.
/// </summary>
public class ThemeProfileItemHistoryViewModel
{
    public ThemeProfileSummary Profile { get; set; }

    public ThemeProfileItem Item { get; set; }

    public AdminListContext<ThemeProfileItemVersionSummary> List { get; set; }
}
