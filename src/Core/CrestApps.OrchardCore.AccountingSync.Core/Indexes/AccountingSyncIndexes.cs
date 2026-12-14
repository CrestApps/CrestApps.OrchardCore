using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.AccountingSync.Core.Indexes;

/// <summary>
/// Maps a mapping to its provider, kind and the ids on both sides, for lookups and the list.
/// </summary>
public sealed class AccountingMappingIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the provider.
    /// </summary>
    public string ProviderName { get; set; }

    /// <summary>
    /// Gets or sets the kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the site's record.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the record at the accounting package.
    /// </summary>
    public string ExternalId { get; set; }
}

/// <summary>
/// Maps <see cref="AccountingMapping"/> to <see cref="AccountingMappingIndex"/>.
/// </summary>
public sealed class AccountingMappingIndexProvider : IndexProvider<AccountingMapping>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingMappingIndexProvider"/> class.
    /// </summary>
    public AccountingMappingIndexProvider()
    {
        CollectionName = AccountingSyncConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AccountingMapping> context)
        => context.For<AccountingMappingIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(mapping => new AccountingMappingIndex
            {
                ItemId = mapping.ItemId,
                ProviderName = AccountingSyncIndexSchema.Trim(mapping.ProviderName, 50),
                Kind = AccountingSyncIndexSchema.Trim(mapping.Kind, 50),
                LocalId = AccountingSyncIndexSchema.Trim(mapping.LocalId, 255),
                ExternalId = AccountingSyncIndexSchema.Trim(mapping.ExternalId, 255),
            });
}

/// <summary>
/// Maps a sync log entry to its key, provider, kind, the ids on both sides, its status and when it was queued, for the
/// once-only checks and the log.
/// </summary>
public sealed class AccountingSyncEntryIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the key.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the provider.
    /// </summary>
    public string ProviderName { get; set; }

    /// <summary>
    /// Gets or sets the kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the site's record.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the record at the accounting package.
    /// </summary>
    public string ExternalId { get; set; }

    /// <summary>
    /// Gets or sets the state of the entry.
    /// </summary>
    public LeasedWorkItemStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when the entry was queued (UTC).
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Maps <see cref="AccountingSyncEntry"/> to <see cref="AccountingSyncEntryIndex"/>.
/// </summary>
public sealed class AccountingSyncEntryIndexProvider : IndexProvider<AccountingSyncEntry>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AccountingSyncEntryIndexProvider"/> class.
    /// </summary>
    public AccountingSyncEntryIndexProvider()
    {
        CollectionName = AccountingSyncConstants.LogCollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AccountingSyncEntry> context)
        => context.For<AccountingSyncEntryIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new AccountingSyncEntryIndex
            {
                ItemId = entry.ItemId,
                Key = AccountingSyncIndexSchema.Trim(entry.Key, 255),
                ProviderName = AccountingSyncIndexSchema.Trim(entry.ProviderName, 50),
                Kind = AccountingSyncIndexSchema.Trim(entry.Kind, 50),
                LocalId = AccountingSyncIndexSchema.Trim(entry.LocalId, 255),
                ExternalId = AccountingSyncIndexSchema.Trim(entry.ExternalId, 255),
                Status = entry.Status,
                CreatedUtc = entry.CreatedUtc,
            });
}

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
            table.CreateIndex("IDX_AccountingSyncEntry_Local", nameof(AccountingSyncEntryIndex.Kind), nameof(AccountingSyncEntryIndex.LocalId), "DocumentId");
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
