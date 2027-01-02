using CrestApps.OrchardCore.ProfessionalServices.Analytics.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Migrations;

/// <summary>
/// Creates the snapshot and insight index tables.
/// </summary>
internal sealed class ProfessionalServicesAnalyticsMigrations : DataMigration
{
    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await KpiSnapshotIndexProvider.CreateAsync(SchemaBuilder);
        await InsightIndexProvider.CreateAsync(SchemaBuilder);

        return 2;
    }

    /// <summary>
    /// Creates the insight index table on a site that has the snapshots.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await InsightIndexProvider.CreateAsync(SchemaBuilder);

        return 2;
    }
}
