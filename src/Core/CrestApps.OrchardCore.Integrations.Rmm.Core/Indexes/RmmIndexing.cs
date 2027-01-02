using YesSql.Sql;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;

/// <summary>
/// The column lengths and the schema of the RMM indexes.
/// </summary>
public static class RmmIndexing
{
    /// <summary>The length of an item id.</summary>
    public const int IdLength = 26;

    /// <summary>The length of a short value.</summary>
    public const int ShortLength = 64;

    /// <summary>The length of a name.</summary>
    public const int NameLength = 255;

    /// <summary>The length of another module's id.</summary>
    public const int ForeignIdLength = 64;

    /// <summary>The length of an id in the RMM tool.</summary>
    public const int ExternalIdLength = 128;

    /// <summary>
    /// Cuts a value to a column's length.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="length">The length.</param>
    /// <returns>The value, cut.</returns>
    public static string Cut(string value, int length)
        => string.IsNullOrEmpty(value) || value.Length <= length ? value : value[..length];

    /// <summary>
    /// Creates the index tables.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = RmmConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<RmmConnectionIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(IdLength))
            .Column<string>("Name", column => column.Nullable().WithLength(NameLength))
            .Column<string>("Provider", column => column.Nullable().WithLength(ShortLength))
            .Column<bool>("Enabled"),
            collection: collection);
        await schemaBuilder.AlterIndexTableAsync<RmmConnectionIndex>(table => table.CreateIndex("IDX_RmmConnectionIndex_ItemId", "ItemId"), collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<RmmAccountMappingIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(IdLength))
            .Column<string>("ConnectionId", column => column.Nullable().WithLength(IdLength))
            .Column<string>("ExternalOrganizationId", column => column.Nullable().WithLength(ExternalIdLength))
            .Column<string>("AccountId", column => column.Nullable().WithLength(ForeignIdLength)),
            collection: collection);
        await schemaBuilder.AlterIndexTableAsync<RmmAccountMappingIndex>(table =>
        {
            table.CreateIndex("IDX_RmmAccountMappingIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_RmmAccountMappingIndex_Org", "ConnectionId", "ExternalOrganizationId");
            table.CreateIndex("IDX_RmmAccountMappingIndex_Account", "AccountId");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<RmmAlertIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(IdLength))
            .Column<string>("ConnectionId", column => column.Nullable().WithLength(IdLength))
            .Column<string>("AlertKey", column => column.Nullable().WithLength(ExternalIdLength))
            .Column<string>("Status", column => column.Nullable().WithLength(20))
            .Column<string>("AccountId", column => column.Nullable().WithLength(ForeignIdLength))
            .Column<string>("TicketId", column => column.Nullable().WithLength(ForeignIdLength))
            .Column<string>("Severity", column => column.Nullable().WithLength(ShortLength))
            .Column<DateTime>("RaisedUtc")
            .Column<DateTime>("ClearedUtc", column => column.Nullable())
            .Column<string>("Title", column => column.Nullable().WithLength(NameLength))
            .Column<string>("DeviceName", column => column.Nullable().WithLength(NameLength)),
            collection: collection);
        await schemaBuilder.AlterIndexTableAsync<RmmAlertIndex>(table =>
        {
            table.CreateIndex("IDX_RmmAlertIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_RmmAlertIndex_Key", "ConnectionId", "AlertKey", "Status");
            table.CreateIndex("IDX_RmmAlertIndex_Account", "AccountId", "RaisedUtc");
            table.CreateIndex("IDX_RmmAlertIndex_Raised", "RaisedUtc");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<RmmDeviceIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(IdLength))
            .Column<string>("ConnectionId", column => column.Nullable().WithLength(IdLength))
            .Column<string>("ExternalId", column => column.Nullable().WithLength(ExternalIdLength))
            .Column<string>("AccountId", column => column.Nullable().WithLength(ForeignIdLength))
            .Column<bool>("Active")
            .Column<DateTime>("SyncedUtc"),
            collection: collection);
        await schemaBuilder.AlterIndexTableAsync<RmmDeviceIndex>(table =>
        {
            table.CreateIndex("IDX_RmmDeviceIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_RmmDeviceIndex_External", "ConnectionId", "ExternalId");
            table.CreateIndex("IDX_RmmDeviceIndex_Account", "AccountId", "Active");
        }, collection: collection);
    }
}
