using CrestApps.OrchardCore.YesSql.Core.Records;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Resources.Migrations;

/// <summary>
/// Creates the table of record links, the links between records of any modules.
/// </summary>
internal sealed class RecordLinkMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await RecordLinkIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}
