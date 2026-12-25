using YesSql.Sql;

namespace CrestApps.OrchardCore.Boards.Core.Indexes;

/// <summary>
/// Creates the board index table.
/// </summary>
public static class BoardsIndexSchema
{
    /// <summary>
    /// Creates the table and its indexes.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task that completes when the table exists.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = BoardsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<BoardIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("Source", column => column.Nullable().WithLength(64))
            .Column<string>("OwnerId", column => column.Nullable().WithLength(64))
            .Column<string>("SharedWithTeamId", column => column.Nullable().WithLength(64))
            .Column<int>("Order")
            .Column<DateTime>("ModifiedUtc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<BoardIndex>(table =>
        {
            table.CreateIndex("IDX_BoardIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_BoardIndex_Source", "Source", "Order");
            table.CreateIndex("IDX_BoardIndex_Owner", "OwnerId", "Source");
            table.CreateIndex("IDX_BoardIndex_Modified", "ModifiedUtc");
        }, collection: collection);
    }
}
