using YesSql.Indexes;

namespace CrestApps.OrchardCore.ThemeDesigner.Indexes;

/// <summary>
/// Lists the published versions of a profile without reading their items.
/// </summary>
public sealed class ThemeProfileVersionIndex : MapIndex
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
    /// Gets or sets which publish of the profile it was.
    /// </summary>
    public int Number { get; set; }

    /// <summary>
    /// Gets or sets how many items it has.
    /// </summary>
    public int ItemCount { get; set; }

    /// <summary>
    /// Gets or sets the UTC time it was published.
    /// </summary>
    public DateTime PublishedUtc { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who published it.
    /// </summary>
    public string PublishedBy { get; set; }
}
