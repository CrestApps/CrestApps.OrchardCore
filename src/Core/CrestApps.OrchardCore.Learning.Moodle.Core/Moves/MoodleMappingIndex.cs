using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Finds the answers of a Moodle site.
/// </summary>
public sealed class MoodleMappingIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the key of the Moodle site.
    /// </summary>
    public string SiteKey { get; set; }

    /// <summary>
    /// Gets or sets the version.
    /// </summary>
    public int Version { get; set; }
}
