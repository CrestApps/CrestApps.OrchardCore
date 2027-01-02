using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// Finds what people decided about a Moodle site.
/// </summary>
public sealed class MoodleReviewIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the Moodle site.
    /// </summary>
    public string SiteKey { get; set; }
}
