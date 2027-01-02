namespace CrestApps.OrchardCore.ThemeDesigner.Models;

/// <summary>
/// An item as it was saved in its profile once.
/// </summary>
public sealed class ThemeProfileItemVersion
{
    /// <summary>
    /// Gets or sets the identifier of the version.
    /// </summary>
    public string VersionId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the profile.
    /// </summary>
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the item as it was saved.
    /// </summary>
    public ThemeProfileItem Item { get; set; }

    /// <summary>
    /// Gets or sets how the item came to be like this.
    /// </summary>
    public ThemeProfileItemVersionSource Source { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the item was saved.
    /// </summary>
    public DateTime RecordedUtc { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who saved it.
    /// </summary>
    public string UserName { get; set; }
}
