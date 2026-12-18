using CrestApps.OrchardCore.Psa.Analytics.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Psa.Analytics.Migrations;

/// <summary>
/// Creates the snapshot and insight index tables.
/// </summary>
internal sealed class PsaAnalyticsMigrations : DataMigration
{
    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await PsaKpiSnapshotIndexProvider.CreateAsync(SchemaBuilder);
        await PsaInsightIndexProvider.CreateAsync(SchemaBuilder);

        return 2;
    }

    /// <summary>
    /// Creates the insight index table on a site that has the snapshots.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await PsaInsightIndexProvider.CreateAsync(SchemaBuilder);

        return 2;
    }
}
