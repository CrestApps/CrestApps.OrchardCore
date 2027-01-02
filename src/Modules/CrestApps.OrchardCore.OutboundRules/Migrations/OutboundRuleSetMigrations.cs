using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.OutboundRules.Migrations;

/// <summary>
/// Creates the index of the rules that decisions were made with.
/// </summary>
internal sealed class OutboundRuleSetMigrations : DataMigration
{
    /// <summary>
    /// Creates the index.
    /// </summary>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<OutboundRuleSetIndex>(table => table
            .Column<string>(nameof(OutboundRuleSetIndex.Version), column => column.NotNull().Unique().WithLength(OutboundRuleSetIndex.VersionLength)),
            collection: OutboundRulesConstants.CollectionName);

        return 1;
    }
}
