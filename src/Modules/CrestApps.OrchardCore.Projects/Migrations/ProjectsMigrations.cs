using CrestApps.OrchardCore.Projects.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Projects.Migrations;

/// <summary>
/// Creates the tables of Projects.
/// </summary>
internal sealed class ProjectsMigrations : DataMigration
{
    /// <summary>
    /// Creates the project, member, task, type, template and change order tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await ProjectsIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}
