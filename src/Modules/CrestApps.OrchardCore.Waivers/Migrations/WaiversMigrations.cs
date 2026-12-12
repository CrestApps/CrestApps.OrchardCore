using CrestApps.OrchardCore.Waivers.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Waivers.Migrations;

/// <summary>
/// Creates the waiver document and signature tables.
/// </summary>
internal sealed class WaiversMigrations : DataMigration
{
    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await WaiversIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}
