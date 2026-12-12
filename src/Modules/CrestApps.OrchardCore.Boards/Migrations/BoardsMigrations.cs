using CrestApps.OrchardCore.Boards.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Boards.Migrations;

/// <summary>
/// Creates the board table.
/// </summary>
internal sealed class BoardsMigrations : DataMigration
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await BoardsIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}
