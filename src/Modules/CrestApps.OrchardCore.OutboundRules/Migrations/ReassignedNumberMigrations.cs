using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.OutboundRules.Migrations;

/// <summary>
/// Creates the index of the answers about reassigned numbers.
/// </summary>
internal sealed class ReassignedNumberMigrations : DataMigration
{
    /// <summary>
    /// Creates the table and its lookups: by number, and what is past its time.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<ReassignedNumberIndex>(table => table
            .Column<string>(nameof(ReassignedNumberIndex.Number), column => column.WithLength(OutboundDecisionIndex.DestinationLength))
            .Column<DateTime>(nameof(ReassignedNumberIndex.AskedUtc)),
            collection: OutboundRulesConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<ReassignedNumberIndex>(table =>
        {
            table.CreateIndex(
                "IDX_ReassignedNumberIndex_Number",
                nameof(ReassignedNumberIndex.Number),
                nameof(ReassignedNumberIndex.AskedUtc),
                "DocumentId");
            table.CreateIndex(
                "IDX_ReassignedNumberIndex_Asked",
                nameof(ReassignedNumberIndex.AskedUtc),
                "DocumentId");
        }, collection: OutboundRulesConstants.CollectionName);

        return 1;
    }
}
