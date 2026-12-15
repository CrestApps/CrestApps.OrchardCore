using CrestApps.OrchardCore.Psa.Analytics.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Psa.Analytics.Migrations;

/// <summary>
/// Creates the snapshot index table.
/// </summary>
internal sealed class PsaAnalyticsMigrations : DataMigration
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await PsaKpiSnapshotIndexProvider.CreateAsync(SchemaBuilder);

        return 1;
    }
}
