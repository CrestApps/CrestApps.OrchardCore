using YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Maps saved answers to their index.
/// </summary>
public sealed class MoodleMappingIndexProvider : IndexProvider<MoodleMapping>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleMappingIndexProvider"/> class.
    /// </summary>
    public MoodleMappingIndexProvider()
    {
        CollectionName = MoodleConstants.MoveCollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<MoodleMapping> context)
        => context
            .For<MoodleMappingIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(mapping => new MoodleMappingIndex
            {
                ItemId = mapping.ItemId,
                SiteKey = mapping.SiteKey,
                Version = mapping.Version,
            });
}
