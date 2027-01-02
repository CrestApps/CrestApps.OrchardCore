using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.OutboundRules.Migrations;

/// <summary>
/// Creates the index of the campaign checks.
/// </summary>
internal sealed class OutboundPreviewMigrations : DataMigration
{
    /// <summary>
    /// Creates the table and its lookups: by campaign, by check, and what is past its time.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<OutboundPreviewIndex>(table => table
            .Column<string>(nameof(OutboundPreviewIndex.ItemId), column => column.WithLength(26))
            .Column<string>(nameof(OutboundPreviewIndex.SubjectKey), column => column.NotNull().Unique().WithLength(OutboundPreviewIndex.SubjectKeyLength))
            .Column<DateTime>(nameof(OutboundPreviewIndex.CreatedUtc)),
            collection: OutboundRulesConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<OutboundPreviewIndex>(table =>
        {
            table.CreateIndex(
                "IDX_OutboundPreviewIndex_ItemId",
                nameof(OutboundPreviewIndex.ItemId),
                "DocumentId");
            table.CreateIndex(
                "IDX_OutboundPreviewIndex_Created",
                nameof(OutboundPreviewIndex.CreatedUtc),
                "DocumentId");
        }, collection: OutboundRulesConstants.CollectionName);

        return 1;
    }
}
