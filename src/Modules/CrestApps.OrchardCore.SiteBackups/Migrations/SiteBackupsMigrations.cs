using CrestApps.OrchardCore.SiteBackups.Core.Indexes;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.SiteBackups.Migrations;

/// <summary>
/// Creates the tables the records of backups are found by.
/// </summary>
internal sealed class SiteBackupsMigrations : DataMigration
{
    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await LeasedWorkItemIndexSchema.CreateAsync(SchemaBuilder, SiteBackupsConstants.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<SiteBackupIndex>(table => table
            .Column<string>(nameof(SiteBackupIndex.ItemId), column => column.WithLength(26))
            .Column<string>(nameof(SiteBackupIndex.SiteId), column => column.WithLength(26))
            .Column<LeasedWorkItemStatus>(nameof(SiteBackupIndex.Status))
            .Column<DateTime>(nameof(SiteBackupIndex.CreatedUtc), column => column.NotNull())
            .Column<DateTime>(nameof(SiteBackupIndex.TakenUtc), column => column.Nullable())
            .Column<DateTime>(nameof(SiteBackupIndex.EndedUtc), column => column.Nullable()),
            collection: SiteBackupsConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<SiteBackupIndex>(table =>
        {
            table.CreateIndex("IDX_SiteBackupIndex_ItemId", nameof(SiteBackupIndex.ItemId), "DocumentId");
            table.CreateIndex("IDX_SiteBackupIndex_Site", nameof(SiteBackupIndex.SiteId), nameof(SiteBackupIndex.CreatedUtc), nameof(SiteBackupIndex.Status), "DocumentId");
        }, collection: SiteBackupsConstants.CollectionName);

        return 1;
    }
}
