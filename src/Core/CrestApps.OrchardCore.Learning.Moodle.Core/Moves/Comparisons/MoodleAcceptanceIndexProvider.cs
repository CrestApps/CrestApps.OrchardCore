using YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// Indexes the accepted differences.
/// </summary>
public sealed class MoodleAcceptanceIndexProvider : IndexProvider<MoodleAcceptance>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleAcceptanceIndexProvider"/> class.
    /// </summary>
    public MoodleAcceptanceIndexProvider()
    {
        CollectionName = MoodleConstants.MoveCollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<MoodleAcceptance> context)
        => context
            .For<MoodleAcceptanceIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(acceptance => new MoodleAcceptanceIndex
            {
                ItemId = acceptance.ItemId,
                SiteKey = acceptance.SiteKey,
                RecordKey = MoodleAcceptance.GetRecordKey(acceptance.SiteKey, acceptance.SourceKind, acceptance.SourceId),
            });
}
