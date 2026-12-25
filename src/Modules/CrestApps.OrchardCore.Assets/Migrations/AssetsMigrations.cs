using CrestApps.OrchardCore.Assets.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Assets.Migrations;

/// <summary>
/// Creates the Assets index tables.
/// </summary>
internal sealed class AssetsMigrations : DataMigration
{
    /// <summary>
    /// Creates the tables, with the configuration item columns and the external key table.
    /// </summary>
    /// <returns>The migration version.</returns>
    public async Task<int> CreateAsync()
    {
        await AssetsIndexSchema.CreateAsync(SchemaBuilder);

        return 2;
    }

    // PSA lane wp11
    /// <summary>
    /// Adds the life cycle state and warranty end to the asset index and the external key table.
    /// </summary>
    /// <returns>The migration version.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await AssetsIndexSchema.CreateCmdbAsync(SchemaBuilder);

        return 2;
    }
}

/// <summary>
/// Creates the software license tables of the Software Licenses feature.
/// </summary>
internal sealed class SoftwareLicenseMigrations : DataMigration
{
    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <returns>The migration version.</returns>
    public async Task<int> CreateAsync()
    {
        await AssetsIndexSchema.CreateSoftwareAsync(SchemaBuilder);

        return 1;
    }
}
