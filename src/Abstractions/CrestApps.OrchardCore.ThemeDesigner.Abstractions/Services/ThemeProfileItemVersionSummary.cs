using CrestApps.OrchardCore.ThemeDesigner.Models;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// A version of an item, without its content.
/// </summary>
public sealed class ThemeProfileItemVersionSummary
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
    /// Gets or sets the identifier of the item.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the name the item had.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets how the item came to be like this.
    /// </summary>
    public ThemeProfileItemVersionSource Source { get; set; }

    /// <summary>
    /// Gets or sets whether the profile only left out the site's own item then.
    /// </summary>
    public bool Hidden { get; set; }

    /// <summary>
    /// Gets or sets the length of the source text, in characters.
    /// </summary>
    public int Length { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the item was saved.
    /// </summary>
    public DateTime RecordedUtc { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who saved it.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets whether the item is like this now.
    /// </summary>
    public bool IsCurrent { get; set; }
}
