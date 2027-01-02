using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Indexes;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;
using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Migrations;

/// <summary>
/// Creates the tables of the registry files and of the copies built from them.
/// </summary>
public sealed class RegistryFileMigrations : DataMigration
{
    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <returns>The migration's version.</returns>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<RegistryFileIndex>(table => table
            .Column<string>(nameof(RegistryFileIndex.ItemId), column => column.NotNull().WithLength(26))
            .Column<RegistryFileStatus>(nameof(RegistryFileIndex.Status))
            .Column<DateTime>(nameof(RegistryFileIndex.CreatedUtc)),
            collection: DncRegistryConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<RegistryFileIndex>(table => table
            .CreateIndex("IDX_DNC_RegistryFileIndex_DocumentId", "DocumentId", nameof(RegistryFileIndex.ItemId), nameof(RegistryFileIndex.Status)),
            collection: DncRegistryConstants.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<RegistryCopyIndex>(table => table
            .Column<string>(nameof(RegistryCopyIndex.Country), column => column.NotNull().Unique().WithLength(2)),
            collection: DncRegistryConstants.CollectionName);

        // Plain rows, not documents: a copy holds millions of numbers, and each is only a keyed hash.
        await SchemaBuilder.CreateTableAsync(RegistryNumberTable.Name, table => table
            .Column<long>(RegistryNumberTable.CopyNumberColumn, column => column.NotNull())
            .Column<long>(RegistryNumberTable.NumberHashColumn, column => column.NotNull()));

        await SchemaBuilder.AlterTableAsync(RegistryNumberTable.Name, table => table
            .CreateIndex("IDX_DNC_RegistryNumber_Copy_Hash", RegistryNumberTable.CopyNumberColumn, RegistryNumberTable.NumberHashColumn));

        return 1;
    }
}
