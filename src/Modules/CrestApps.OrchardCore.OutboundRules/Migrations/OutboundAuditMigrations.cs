using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.OutboundRules.Migrations;

/// <summary>
/// Creates the index of the checks of past decisions.
/// </summary>
internal sealed class OutboundAuditMigrations : DataMigration
{
    /// <summary>
    /// Creates the index.
    /// </summary>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<OutboundAuditIndex>(table => table
            .Column<string>(nameof(OutboundAuditIndex.ItemId), column => column.WithLength(26))
            .Column<DateTime>(nameof(OutboundAuditIndex.CreatedUtc)),
            collection: OutboundRulesConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<OutboundAuditIndex>(table =>
        {
            table.CreateIndex(
                "IDX_OutboundAuditIndex_ItemId",
                nameof(OutboundAuditIndex.ItemId),
                "DocumentId");
            table.CreateIndex(
                "IDX_OutboundAuditIndex_Created",
                nameof(OutboundAuditIndex.CreatedUtc),
                "DocumentId");
        }, collection: OutboundRulesConstants.CollectionName);

        return 1;
    }
}
