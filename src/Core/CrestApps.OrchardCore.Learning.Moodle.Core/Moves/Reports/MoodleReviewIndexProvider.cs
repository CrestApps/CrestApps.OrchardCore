using YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// Maps what people decided to its index.
/// </summary>
public sealed class MoodleReviewIndexProvider : IndexProvider<MoodleReview>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleReviewIndexProvider"/> class.
    /// </summary>
    public MoodleReviewIndexProvider()
    {
        CollectionName = MoodleConstants.MoveCollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<MoodleReview> context)
        => context
            .For<MoodleReviewIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(review => new MoodleReviewIndex
            {
                ItemId = review.ItemId,
                SiteKey = review.SiteKey,
            });
}
