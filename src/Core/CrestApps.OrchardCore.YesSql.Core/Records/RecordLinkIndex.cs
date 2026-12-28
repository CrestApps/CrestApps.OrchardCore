using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Records;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.YesSql.Core.Records;

/// <summary>
/// One row per record link, so a record finds the links made on it and the links made to it.
/// </summary>
public sealed class RecordLinkIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the record kind of the record the link was made on.
    /// </summary>
    public string FromKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the link was made on.
    /// </summary>
    public string FromId { get; set; }

    /// <summary>
    /// Gets or sets the record kind of the record it links to.
    /// </summary>
    public string ToKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record it links to.
    /// </summary>
    public string ToId { get; set; }

    /// <summary>
    /// Gets or sets the link kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets when the link was made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Maps each record link to its <see cref="RecordLinkIndex"/> row.
/// </summary>
public sealed class RecordLinkIndexProvider : IndexProvider<RecordLink>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkIndexProvider"/> class.
    /// </summary>
    public RecordLinkIndexProvider()
    {
        CollectionName = RecordLinkConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RecordLink> context)
        => context.For<RecordLinkIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(link => new RecordLinkIndex
            {
                ItemId = link.ItemId,
                FromKind = link.From.Kind,
                FromId = link.From.Id,
                ToKind = link.To.Kind,
                ToId = link.To.Id,
                Kind = link.Kind,
                CreatedUtc = link.CreatedUtc,
            });
}

/// <summary>
/// Creates the record link index table. The Resources module's migration calls it once per tenant.
/// </summary>
public static class RecordLinkIndexSchema
{
    /// <summary>
    /// Creates the <see cref="RecordLinkIndex"/> table in the record links collection, with its lookups from each end.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<RecordLinkIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("FromKind", column => column.WithLength(RecordLinkConstants.KindLength))
            .Column<string>("FromId", column => column.WithLength(RecordLinkConstants.IdLength))
            .Column<string>("ToKind", column => column.WithLength(RecordLinkConstants.KindLength))
            .Column<string>("ToId", column => column.WithLength(RecordLinkConstants.IdLength))
            .Column<string>("Kind", column => column.WithLength(RecordLinkConstants.KindLength))
            .Column<DateTime>("CreatedUtc"),
            collection: RecordLinkConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<RecordLinkIndex>(table =>
        {
            table.CreateIndex("IDX_RecordLinkIndex_ItemId", "ItemId", "DocumentId");

            // The record's id comes first: the store looks a record's links up by id and checks the kinds in memory.
            table.CreateIndex("IDX_RecordLinkIndex_From", "FromId", "FromKind", "Kind", "DocumentId");
            table.CreateIndex("IDX_RecordLinkIndex_To", "ToId", "ToKind", "Kind", "DocumentId");
            table.CreateIndex("IDX_RecordLinkIndex_Kind", "Kind", "ToKind", "DocumentId");
        }, collection: RecordLinkConstants.CollectionName);
    }
}
