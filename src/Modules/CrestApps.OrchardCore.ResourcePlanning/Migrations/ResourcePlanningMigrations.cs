using CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.ResourcePlanning.Migrations;

/// <summary>
/// Creates the index tables of Resource Planning.
/// </summary>
internal sealed class ResourcePlanningMigrations : DataMigration
{
    /// <summary>
    /// Creates everything.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await ResourcePlanningIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}
