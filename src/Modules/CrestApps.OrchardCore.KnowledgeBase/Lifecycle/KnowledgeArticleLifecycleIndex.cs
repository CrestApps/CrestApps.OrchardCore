using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// The latest version of each article with a lifecycle: its state, owner and review date, for the articles data set
/// and for scheduling the reviews of articles written before Follow-ups was turned on.
/// </summary>
public sealed class KnowledgeArticleLifecycleIndex : MapIndex
{
    public string ContentItemId { get; set; }

    public string Title { get; set; }

    public string OwnerId { get; set; }

    public KnowledgeArticleState State { get; set; }

    public DateTime? ReviewDate { get; set; }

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
            .Column<bool>("KnownError")
            .Column<DateTime>("ModifiedUtc", column => column.Nullable()));

        await schemaBuilder.AlterIndexTableAsync<KnowledgeArticleLifecycleIndex>(table => table
            .CreateIndex("IDX_KnowledgeArticleLifecycle_Item", "ContentItemId", "DocumentId"));

        await schemaBuilder.AlterIndexTableAsync<KnowledgeArticleLifecycleIndex>(table => table
            .CreateIndex("IDX_KnowledgeArticleLifecycle_Review", "ReviewDate", "DocumentId"));
    }
}
