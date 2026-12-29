using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// An earlier version of an item next to the item as it is.
/// </summary>
public class ThemeProfileItemVersionViewModel
{
    public ThemeProfileSummary Profile { get; set; }

    public ThemeProfileItemVersion Version { get; set; }

    /// <summary>
    /// Gets or sets the item as it is now, or <see langword="null"/> when it was taken out of the profile.
    /// </summary>
    public ThemeProfileItem Current { get; set; }
}
