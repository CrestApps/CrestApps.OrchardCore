using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Finds the sources.
/// </summary>
public sealed class MoodleSourceIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the key of the Moodle site.
    /// </summary>
    public string SiteKey { get; set; }

    /// <summary>
    /// Gets or sets when the source was made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
