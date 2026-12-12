using YesSql.Sql;

namespace CrestApps.OrchardCore.Rates.Core.Indexes;

/// <summary>
/// Creates the index tables of Rates.
/// </summary>
public static class RatesIndexSchema
{
    /// <summary>
    /// Creates the work role and rate card tables.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = RatesConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<WorkRoleIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Code", column => column.Nullable().WithLength(50))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<bool>("Active", column => column.WithDefault(true)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<WorkRoleIndex>(table =>
        {
            table.CreateIndex("IDX_WorkRoleIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_WorkRoleIndex_Code", "Code");
            table.CreateIndex("IDX_WorkRoleIndex_Name", "Active", "Name");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<RateCardIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("ScopeKind", column => column.Nullable().WithLength(50))
            .Column<string>("ScopeKey", column => column.Nullable().WithLength(255))
            .Column<string>("Currency", column => column.Nullable().WithLength(3))
            .Column<DateTime>("EffectiveFrom")
            .Column<DateTime?>("EffectiveTo", column => column.Nullable())
            .Column<string>("Status", column => column.Nullable().WithLength(20)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<RateCardIndex>(table =>
        {
            table.CreateIndex("IDX_RateCardIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_RateCardIndex_Scope", "Status", "ScopeKey", "EffectiveFrom");
            table.CreateIndex("IDX_RateCardIndex_Name", "Name");
        }, collection: collection);
    }
}
