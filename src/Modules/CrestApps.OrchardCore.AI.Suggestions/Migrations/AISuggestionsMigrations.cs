using CrestApps.OrchardCore.AI.Suggestions.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.AI.Suggestions.Migrations;

/// <summary>
/// Creates the suggestion index table.
/// </summary>
internal sealed class AISuggestionsMigrations : DataMigration
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await AISuggestionIndexing.CreateAsync(SchemaBuilder);

        return 1;
    }
}
