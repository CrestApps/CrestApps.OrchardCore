using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.AccountingSync.Core.Indexes;

/// <summary>
/// Creates the tables of accounting sync, and lists its index providers.
/// </summary>
public static class AccountingSyncIndexSchema
{
    /// <summary>
    /// Returns the index providers of accounting sync, the leased work queue's included.
    /// </summary>
    /// <returns>The index providers.</returns>
    public static IIndexProvider[] IndexProviders()
        =>
        [
            new AccountingMappingIndexProvider(),
            new AccountingSyncEntryIndexProvider(),
            new LeasedWorkItemIndexProvider<AccountingSyncEntry>(AccountingSyncConstants.LogCollectionName),
        ];

    /// <summary>
    /// Creates the mapping, sync log and work queue tables.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<AccountingMappingIndex>(table => table
            .Column<string>(nameof(AccountingMappingIndex.ItemId), column => column.WithLength(26))
            .Column<string>(nameof(AccountingMappingIndex.ProviderName), column => column.Nullable().WithLength(50))
            .Column<string>(nameof(AccountingMappingIndex.Kind), column => column.Nullable().WithLength(50))
            .Column<string>(nameof(AccountingMappingIndex.LocalId), column => column.Nullable().WithLength(255))
            .Column<string>(nameof(AccountingMappingIndex.ExternalId), column => column.Nullable().WithLength(255)),
            collection: AccountingSyncConstants.CollectionName);

        await schemaBuilder.AlterIndexTableAsync<AccountingMappingIndex>(table =>
        {
            table.CreateIndex("IDX_AccountingMapping_ItemId", nameof(AccountingMappingIndex.ItemId), "DocumentId");
            table.CreateIndex("IDX_AccountingMapping_Local", nameof(AccountingMappingIndex.ProviderName), nameof(AccountingMappingIndex.Kind), nameof(AccountingMappingIndex.LocalId), "DocumentId");
        }, collection: AccountingSyncConstants.CollectionName);

        await schemaBuilder.CreateMapIndexTableAsync<AccountingSyncEntryIndex>(table => table
            .Column<string>(nameof(AccountingSyncEntryIndex.ItemId), column => column.WithLength(26))
            .Column<string>(nameof(AccountingSyncEntryIndex.Key), column => column.Nullable().WithLength(255))
            .Column<string>(nameof(AccountingSyncEntryIndex.ProviderName), column => column.Nullable().WithLength(50))
            .Column<string>(nameof(AccountingSyncEntryIndex.Kind), column => column.Nullable().WithLength(50))
            .Column<string>(nameof(AccountingSyncEntryIndex.LocalId), column => column.Nullable().WithLength(255))
            .Column<string>(nameof(AccountingSyncEntryIndex.ExternalId), column => column.Nullable().WithLength(255))
            .Column<LeasedWorkItemStatus>(nameof(AccountingSyncEntryIndex.Status))
            .Column<DateTime>(nameof(AccountingSyncEntryIndex.CreatedUtc)),
            collection: AccountingSyncConstants.LogCollectionName);

        await schemaBuilder.AlterIndexTableAsync<AccountingSyncEntryIndex>(table =>
        {
            table.CreateIndex("IDX_AccountingSyncEntry_ItemId", nameof(AccountingSyncEntryIndex.ItemId), "DocumentId");
            table.CreateIndex("IDX_AccountingSyncEntry_Key", nameof(AccountingSyncEntryIndex.Key), "DocumentId");
            table.CreateIndex("IDX_AccountingSyncEntry_External", nameof(AccountingSyncEntryIndex.ProviderName), nameof(AccountingSyncEntryIndex.Kind), nameof(AccountingSyncEntryIndex.ExternalId), "DocumentId");
            table.CreateIndex("IDX_AccountingSyncEntry_Status", nameof(AccountingSyncEntryIndex.Status), nameof(AccountingSyncEntryIndex.CreatedUtc), "DocumentId");
        }, collection: AccountingSyncConstants.LogCollectionName);

        await LeasedWorkItemIndexSchema.CreateAsync(schemaBuilder, AccountingSyncConstants.LogCollectionName);
    }

    /// <summary>
    /// Cuts a value to a column's length.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="length">The column's length.</param>
    /// <returns>The value, at most <paramref name="length"/> characters.</returns>
    internal static string Trim(string value, int length)
        => value?.Length > length ? value[..length] : value;
}
