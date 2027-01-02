using YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Maps a source to its index.
/// </summary>
public sealed class MoodleSourceIndexProvider : IndexProvider<MoodleSource>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSourceIndexProvider"/> class.
    /// </summary>
    public MoodleSourceIndexProvider()
    {
        CollectionName = MoodleConstants.MoveCollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<MoodleSource> context)
        => context
            .For<MoodleSourceIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(source => new MoodleSourceIndex
            {
                ItemId = source.ItemId,
                SiteKey = source.SiteKey,
                CreatedUtc = source.CreatedUtc,
            });
}
