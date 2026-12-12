using OrchardCore.ContentManagement;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The names of the Knowledge Base Lifecycle feature.
/// </summary>
public static class KnowledgeLifecycleConstants
{
    /// <summary>
    /// The Knowledge Base Lifecycle feature.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.KnowledgeBase.Lifecycle";

    /// <summary>
    /// The approval type of publishing an article of a governed category.
    /// </summary>
    public const string ApprovalType = "KnowledgeArticle";

    /// <summary>
    /// The record link kind from a ticket to the article that documents it.
    /// </summary>
    public const string DocumentedBy = "DocumentedBy";

    /// <summary>
    /// The record link kind from an article to the ticket it documents: the inverse of <see cref="DocumentedBy"/>.
    /// </summary>
    public const string Documents = "Documents";

    /// <summary>
    /// The part of an article's lifecycle.
    /// </summary>
    public const string PartName = "KnowledgeArticleLifecyclePart";

    /// <summary>
    /// The part a governed category's term carries.
    /// </summary>
    public const string GovernancePartName = "KnowledgeCategoryGovernancePart";

    /// <summary>
    /// The notification type of review reminders.
    /// </summary>
    public const string ReviewNotificationType = "KnowledgeArticleReview";
}

/// <summary>
/// Where an article is in its life.
/// </summary>
public enum KnowledgeArticleState
{
    /// <summary>
    /// Being written; readers don't see it.
    /// </summary>
    Draft,

    /// <summary>
    /// Waiting for the approval its governed category asks before it is published.
    /// </summary>
    InReview,

    /// <summary>
    /// Published.
    /// </summary>
    Published,

    /// <summary>
    /// Taken out of the help center on purpose; it stays for the record.
    /// </summary>
    Retired,
}

/// <summary>
/// An article's lifecycle: who owns it, when it is due for review, where it is in its life and whether it describes a
/// known error, with the problem ticket it belongs to.
/// </summary>
public sealed class KnowledgeArticleLifecyclePart : ContentPart
{
    /// <summary>
    /// Gets or sets the user who owns the article and is reminded to review it.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the day the article is due for review.
    /// </summary>
    public DateOnly? ReviewDate { get; set; }

    /// <summary>
    /// Gets or sets the review date its owner was reminded of, so a reminder is sent once per review date.
    /// </summary>
    public DateOnly? ReviewReminderSentFor { get; set; }

    /// <summary>
    /// Gets or sets where the article is in its life.
    /// </summary>
    public KnowledgeArticleState State { get; set; }

    /// <summary>
    /// Gets or sets whether the article describes a known error, with its workaround.
    /// </summary>
    public bool KnownError { get; set; }

    /// <summary>
    /// Gets or sets the problem ticket the known error belongs to.
    /// </summary>
    public string KnownErrorTicketId { get; set; }
}

/// <summary>
/// Makes a knowledge base category governed: publishing an article in it, or in a category under it, needs an approval
/// of the <see cref="KnowledgeLifecycleConstants.ApprovalType"/> type.
/// </summary>
public sealed class KnowledgeCategoryGovernancePart : ContentPart
{
    /// <summary>
    /// Gets or sets whether publishing an article of the category needs approval.
    /// </summary>
    public bool RequiresApproval { get; set; }
}

/// <summary>
/// The latest version of each article with a lifecycle: its state, owner and review date, for the review reminders and
/// the articles data set.
/// </summary>
public sealed class KnowledgeArticleLifecycleIndex : MapIndex
{
    public string ContentItemId { get; set; }

    public string Title { get; set; }

    public string OwnerId { get; set; }

    public KnowledgeArticleState State { get; set; }

    public DateTime? ReviewDate { get; set; }

    public bool ReviewReminderDue { get; set; }

    public bool KnownError { get; set; }

    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Creates the index table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateTableAsync(ISchemaBuilder schemaBuilder)
    {
        await schemaBuilder.CreateMapIndexTableAsync<KnowledgeArticleLifecycleIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("Title", column => column.Nullable().WithLength(KnowledgeArticleLifecycleIndexProvider.MaxTitleLength))
            .Column<string>("OwnerId", column => column.Nullable().WithLength(26))
            .Column<int>("State")
            .Column<DateTime>("ReviewDate", column => column.Nullable())
            .Column<bool>("ReviewReminderDue")
            .Column<bool>("KnownError")
            .Column<DateTime>("ModifiedUtc", column => column.Nullable()));

        await schemaBuilder.AlterIndexTableAsync<KnowledgeArticleLifecycleIndex>(table => table
            .CreateIndex("IDX_KnowledgeArticleLifecycle_Item", "ContentItemId", "DocumentId"));

        await schemaBuilder.AlterIndexTableAsync<KnowledgeArticleLifecycleIndex>(table => table
            .CreateIndex("IDX_KnowledgeArticleLifecycle_Review", "ReviewReminderDue", "ReviewDate", "DocumentId"));
    }
}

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

                    // Due a reminder: it has a review date its owner wasn't reminded of yet, and readers see it.
                    ReviewReminderDue = part.ReviewDate is not null && part.ReviewReminderSentFor != part.ReviewDate && part.State == KnowledgeArticleState.Published && !string.IsNullOrEmpty(part.OwnerId),
                    KnownError = part.KnownError,
                    ModifiedUtc = item.ModifiedUtc,
                };
            });
}
