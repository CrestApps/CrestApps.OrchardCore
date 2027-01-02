using CrestApps.OrchardCore.SiteBackups.Models;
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

        await LeasedWorkItemIndexSchema.CreateAsync(SchemaBuilder, SiteBackupsConstants.RestoreCollectionName);
        await SchemaBuilder.CreateMapIndexTableAsync<SiteRestoreIndex>(table => table
            .Column<string>(nameof(SiteRestoreIndex.ItemId), column => column.WithLength(26))
            .Column<string>(nameof(SiteRestoreIndex.SiteId), column => column.WithLength(26))
            .Column<SiteRestoreKind>(nameof(SiteRestoreIndex.Kind))
            .Column<LeasedWorkItemStatus>(nameof(SiteRestoreIndex.Status))
            .Column<DateTime>(nameof(SiteRestoreIndex.CreatedUtc), column => column.NotNull()),
            collection: SiteBackupsConstants.RestoreCollectionName);
        await SchemaBuilder.AlterIndexTableAsync<SiteRestoreIndex>(table =>
        {
            table.CreateIndex("IDX_SiteRestoreIndex_Site", nameof(SiteRestoreIndex.SiteId), nameof(SiteRestoreIndex.CreatedUtc), nameof(SiteRestoreIndex.Status), "DocumentId");
            table.CreateIndex("IDX_SiteRestoreIndex_Kind", nameof(SiteRestoreIndex.Kind), nameof(SiteRestoreIndex.CreatedUtc), "DocumentId");
        }, collection: SiteBackupsConstants.RestoreCollectionName);

        return 1;
    }
}
