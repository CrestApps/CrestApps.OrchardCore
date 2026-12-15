using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;

/// <summary>Indexes RMM connections.</summary>
public sealed class RmmConnectionIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the provider.</summary>
    public string Provider { get; set; }

    /// <summary>Gets or sets whether the connection is on.</summary>
    public bool Enabled { get; set; }
}

/// <summary>Indexes account mappings.</summary>
public sealed class RmmAccountMappingIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the connection.</summary>
    public string ConnectionId { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string ExternalOrganizationId { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }
}

/// <summary>Indexes RMM alerts.</summary>
public sealed class RmmAlertIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the connection.</summary>
    public string ConnectionId { get; set; }

    /// <summary>Gets or sets the alert key.</summary>
    public string AlertKey { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the ticket.</summary>
    public string TicketId { get; set; }

    /// <summary>Gets or sets the severity.</summary>
    public string Severity { get; set; }

    /// <summary>Gets or sets when it was raised.</summary>
    public DateTime RaisedUtc { get; set; }

    /// <summary>Gets or sets when it cleared.</summary>
    public DateTime? ClearedUtc { get; set; }

    /// <summary>Gets or sets the alert's title, which the alert list searches.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the device's name, which the alert list searches.</summary>
    public string DeviceName { get; set; }
}

/// <summary>Indexes RMM devices.</summary>
public sealed class RmmDeviceIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the connection.</summary>
    public string ConnectionId { get; set; }

    /// <summary>Gets or sets the device's id in the tool.</summary>
    public string ExternalId { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets whether the tool still lists the device.</summary>
    public bool Active { get; set; }

    /// <summary>Gets or sets when it was synced.</summary>
    public DateTime SyncedUtc { get; set; }
}

/// <summary>Maps RMM connections.</summary>
public sealed class RmmConnectionIndexProvider : IndexProvider<RmmConnection>
{
    /// <summary>Initializes a new instance of the <see cref="RmmConnectionIndexProvider"/> class.</summary>
    public RmmConnectionIndexProvider()
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RmmConnection> context)
        => context.For<RmmConnectionIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(connection => new RmmConnectionIndex
            {
                ItemId = connection.ItemId,
                Name = RmmIndexing.Cut(connection.Name, RmmIndexing.NameLength),
                Provider = RmmIndexing.Cut(connection.Provider, RmmIndexing.ShortLength),
                Enabled = connection.Enabled,
            });
}

/// <summary>Maps account mappings.</summary>
public sealed class RmmAccountMappingIndexProvider : IndexProvider<RmmAccountMapping>
{
    /// <summary>Initializes a new instance of the <see cref="RmmAccountMappingIndexProvider"/> class.</summary>
    public RmmAccountMappingIndexProvider()
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RmmAccountMapping> context)
        => context.For<RmmAccountMappingIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(mapping => new RmmAccountMappingIndex
            {
                ItemId = mapping.ItemId,
                ConnectionId = RmmIndexing.Cut(mapping.ConnectionId, RmmIndexing.IdLength),
                ExternalOrganizationId = RmmIndexing.Cut(mapping.ExternalOrganizationId, RmmIndexing.ExternalIdLength),
                AccountId = RmmIndexing.Cut(mapping.AccountId, RmmIndexing.ForeignIdLength),
            });
}

/// <summary>Maps RMM alerts.</summary>
public sealed class RmmAlertIndexProvider : IndexProvider<RmmAlert>
{
    /// <summary>Initializes a new instance of the <see cref="RmmAlertIndexProvider"/> class.</summary>
    public RmmAlertIndexProvider()
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RmmAlert> context)
        => context.For<RmmAlertIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(alert => new RmmAlertIndex
            {
                ItemId = alert.ItemId,
                ConnectionId = RmmIndexing.Cut(alert.ConnectionId, RmmIndexing.IdLength),
                AlertKey = RmmIndexing.Cut(alert.AlertKey, RmmIndexing.ExternalIdLength),
                Status = alert.Status.ToString(),
                AccountId = RmmIndexing.Cut(alert.AccountId, RmmIndexing.ForeignIdLength),
                TicketId = RmmIndexing.Cut(alert.TicketId, RmmIndexing.ForeignIdLength),
                Severity = RmmIndexing.Cut(alert.Severity, RmmIndexing.ShortLength),
                RaisedUtc = alert.RaisedUtc,
                ClearedUtc = alert.ClearedUtc,
                Title = RmmIndexing.Cut(alert.Title, RmmIndexing.NameLength),
                DeviceName = RmmIndexing.Cut(alert.DeviceName, RmmIndexing.NameLength),
            });
}

/// <summary>Maps RMM devices.</summary>
public sealed class RmmDeviceIndexProvider : IndexProvider<RmmDevice>
{
    /// <summary>Initializes a new instance of the <see cref="RmmDeviceIndexProvider"/> class.</summary>
    public RmmDeviceIndexProvider()
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RmmDevice> context)
        => context.For<RmmDeviceIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(device => new RmmDeviceIndex
            {
                ItemId = device.ItemId,
                ConnectionId = RmmIndexing.Cut(device.ConnectionId, RmmIndexing.IdLength),
                ExternalId = RmmIndexing.Cut(device.ExternalId, RmmIndexing.ExternalIdLength),
                AccountId = RmmIndexing.Cut(device.AccountId, RmmIndexing.ForeignIdLength),
                Active = device.Active,
                SyncedUtc = device.SyncedUtc,
            });
}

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
    /// Adds the alert list's search columns (the title and the device's name) to the alert index of a site made before
    /// they were indexed.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task.</returns>
    public static async Task AddAlertSearchColumnsAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.AlterIndexTableAsync<RmmAlertIndex>(table =>
        {
            table.AddColumn<string>("Title", column => column.Nullable().WithLength(NameLength));
            table.AddColumn<string>("DeviceName", column => column.Nullable().WithLength(NameLength));
        }, collection: RmmConstants.CollectionName);
    }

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
