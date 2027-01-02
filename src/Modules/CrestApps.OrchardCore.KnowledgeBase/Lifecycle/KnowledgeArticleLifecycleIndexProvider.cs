using OrchardCore.ContentManagement;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Maps the latest version of an article with a lifecycle to <see cref="KnowledgeArticleLifecycleIndex"/>.
/// </summary>
public sealed class KnowledgeArticleLifecycleIndexProvider : IndexProvider<ContentItem>
{
    /// <summary>
    /// The longest title the index keeps.
    /// </summary>
    public const int MaxTitleLength = 255;

    public override void Describe(DescribeContext<ContentItem> context)
        => context.For<KnowledgeArticleLifecycleIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .When(item => item.Latest && item.Has(KnowledgeLifecycleConstants.PartName))
            .Map(item =>
            {
                var part = item.Get<KnowledgeArticleLifecyclePart>(KnowledgeLifecycleConstants.PartName);

                return new KnowledgeArticleLifecycleIndex
                {
                    ContentItemId = item.ContentItemId,
                    Title = item.DisplayText?.Length > MaxTitleLength ? item.DisplayText[..MaxTitleLength] : item.DisplayText,
                    OwnerId = part.OwnerId,
                    State = part.State,
                    ReviewDate = part.ReviewDate?.ToDateTime(TimeOnly.MinValue),
                    KnownError = part.KnownError,
                    ModifiedUtc = item.ModifiedUtc,
                };
            });
}
