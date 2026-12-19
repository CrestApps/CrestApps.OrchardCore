using CrestApps.OrchardCore.Rates.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Rates.Migrations;

/// <summary>
/// Creates the tables of Rates.
/// </summary>
internal sealed class RatesMigrations : DataMigration
{
    /// <summary>
    /// Creates the work role and rate card tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await RatesIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}
