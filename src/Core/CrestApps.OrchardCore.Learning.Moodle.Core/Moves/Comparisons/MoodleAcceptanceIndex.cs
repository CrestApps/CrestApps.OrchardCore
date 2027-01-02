using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// Finds the accepted differences of a Moodle site, and the one of a record.
/// </summary>
public sealed class MoodleAcceptanceIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the Moodle site.
    /// </summary>
    public string SiteKey { get; set; }

    /// <summary>
    /// Gets or sets the record, as in <see cref="MoodleAcceptance.GetRecordKey"/>.
    /// </summary>
    public string RecordKey { get; set; }
}
