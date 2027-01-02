using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Integrations.Rmm.Migrations;

/// <summary>
/// Creates the tables of the RMM integration.
/// </summary>
internal sealed class RmmMigrations : DataMigration
{
    /// <summary>
    /// Creates the connection, account mapping, alert and device tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await RmmIndexing.CreateAsync(SchemaBuilder);

        return 1;
    }
}
