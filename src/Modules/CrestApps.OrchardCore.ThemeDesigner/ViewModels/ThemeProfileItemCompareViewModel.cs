using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// An item next to what it was when its profile was last published, or to what the site has of its own.
/// </summary>
public class ThemeProfileItemCompareViewModel
{
    public ThemeProfileSummary Profile { get; set; }

    public ThemeProfileItem Item { get; set; }

    /// <summary>
    /// Gets or sets the item as it was last published.
    /// </summary>
    public ThemeProfileItem Published { get; set; }

    /// <summary>
    /// Gets or sets what the site has of its own by the same name.
    /// </summary>
    public ThemeProfileItem Site { get; set; }
}
