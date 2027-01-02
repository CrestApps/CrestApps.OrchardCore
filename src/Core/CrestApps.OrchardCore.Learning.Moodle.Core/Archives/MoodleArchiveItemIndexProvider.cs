using YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Maps the items of the archive to <see cref="MoodleArchiveItemIndex"/> and <see cref="MoodleArchiveAuthorIndex"/>.
/// </summary>
public sealed class MoodleArchiveItemIndexProvider : IndexProvider<MoodleArchiveItem>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleArchiveItemIndexProvider"/> class.
    /// </summary>
    public MoodleArchiveItemIndexProvider()
    {
        CollectionName = MoodleConstants.ArchiveCollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<MoodleArchiveItem> context)
    {
        context
            .For<MoodleArchiveItemIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new MoodleArchiveItemIndex
            {
                ItemId = item.ItemId,
                CourseId = item.CourseId,
                Kind = item.Kind,
                WrittenUtc = item.WrittenUtc,
                SearchText = MoodleArchiveText.ForSearch(item),
            });

        context
            .For<MoodleArchiveAuthorIndex>()
            .ExclusiveToDocumentType()
            .Map(item => item.Posts
                .Select(post => post.UserId)
                .Where(userId => !string.IsNullOrEmpty(userId))
                .Distinct(StringComparer.Ordinal)
                .Select(userId => new MoodleArchiveAuthorIndex { UserId = userId }));
    }
}
