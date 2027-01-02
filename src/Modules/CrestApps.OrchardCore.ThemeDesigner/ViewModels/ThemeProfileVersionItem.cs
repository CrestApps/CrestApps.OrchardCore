using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// An item of a published version, as a row on the page of that version.
/// </summary>
public class ThemeProfileVersionItem
{
    /// <summary>
    /// Gets or sets the identifier of the profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the published version.
    /// </summary>
    public string VersionId { get; set; }

    /// <summary>
    /// Gets or sets the item as it was published.
    /// </summary>
    public ThemeProfileItem Item { get; set; }

    /// <summary>
    /// Gets or sets the kind of item, or <see langword="null"/> when the feature that brings it is off.
    /// </summary>
    public ThemeProfileItemSource Source { get; set; }

    /// <summary>
    /// Gets or sets whether the profile has the item in another state now, or not at all.
    /// </summary>
    public bool IsDifferent { get; set; }
}
