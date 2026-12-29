using YesSql.Indexes;

namespace CrestApps.OrchardCore.ThemeDesigner.Indexes;

/// <summary>
/// Lists the versions of an item without reading their content.
/// </summary>
public sealed class ThemeProfileItemVersionIndex : MapIndex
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
    /// Gets or sets whether the profile only left out the site's own item.
    /// </summary>
    public bool Hidden { get; set; }

    /// <summary>
    /// Gets or sets the hash of the item.
    /// </summary>
    public string Fingerprint { get; set; }

    /// <summary>
    /// Gets or sets the <see cref="Models.ThemeProfileItemVersionSource"/> by name.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the item was saved.
    /// </summary>
    public DateTime RecordedUtc { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who saved it.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets the length of the source text, in characters.
    /// </summary>
    public int Length { get; set; }
}
