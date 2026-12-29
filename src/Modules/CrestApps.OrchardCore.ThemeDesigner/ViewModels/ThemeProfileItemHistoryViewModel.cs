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

    /// <summary>
    /// Gets or sets whether the profile has the item no more. It is then the one that was last saved.
    /// </summary>
    public bool IsTakenOut { get; set; }

    /// <summary>
    /// Gets or sets whether the profile has another item by its name now, whose place it takes when it is rolled back.
    /// </summary>
    public bool TakesPlace { get; set; }

    public AdminListContext<ThemeProfileItemVersionSummary> List { get; set; }
}
