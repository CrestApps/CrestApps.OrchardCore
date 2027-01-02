using YesSql.Sql;

namespace CrestApps.OrchardCore.Tickets.Changes.Indexes;

/// <summary>
/// Creates the change index table.
/// </summary>
public static class ChangeIndexSchema
{
    /// <summary>
    /// Creates the table and its indexes.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<ChangeIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("DeskId", column => column.Nullable().WithLength(26))
            .Column<string>("Number", column => column.Nullable().WithLength(64))
            .Column<string>("ChangeType", column => column.Nullable().WithLength(20))
            .Column<string>("State", column => column.Nullable().WithLength(20))
            .Column<string>("Risk", column => column.Nullable().WithLength(20))
            .Column<DateTime>("PlannedStartUtc", column => column.Nullable())
            .Column<DateTime>("PlannedEndUtc", column => column.Nullable())
            .Column<bool>("IsTemplate", column => column.WithDefault(false)));

        await schemaBuilder.AlterIndexTableAsync<ChangeIndex>(table =>
        {
            table.CreateIndex("IDX_ChangeIndex_ContentItemId", "ContentItemId", "DocumentId");
            table.CreateIndex("IDX_ChangeIndex_State", "IsTemplate", "State", "DeskId", "DocumentId");
            table.CreateIndex("IDX_ChangeIndex_Window", "PlannedStartUtc", "PlannedEndUtc", "DocumentId");
        });
    }
}
