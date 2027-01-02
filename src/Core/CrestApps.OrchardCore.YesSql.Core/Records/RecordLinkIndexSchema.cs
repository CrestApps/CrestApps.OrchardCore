using CrestApps.OrchardCore.Records;
using YesSql.Sql;

namespace CrestApps.OrchardCore.YesSql.Core.Records;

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
