using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// Something the site has of its own, made outside the profiles.
/// </summary>
public class ThemeSiteItemViewModel
{
    public ThemeProfileSummary Profile { get; set; }

    public ThemeProfileItemSource Source { get; set; }

    public ThemeProfileItem Item { get; set; }

    /// <summary>
    /// Gets or sets the profile's item by the same name, if any.
    /// </summary>
    public ThemeProfileItem ProfileItem { get; set; }
}
