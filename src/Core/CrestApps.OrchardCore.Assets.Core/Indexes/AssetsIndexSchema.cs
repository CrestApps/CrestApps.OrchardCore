using YesSql.Sql;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Creates the Assets index tables.
/// </summary>
public static class AssetsIndexSchema
{
    /// <summary>
    /// Creates the tables and their indexes.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task that completes when the tables exist.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = AssetsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<AssetTypeIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("Category", column => column.Nullable().WithLength(32)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AssetTypeIndex>(table => table.CreateIndex("IDX_AssetTypeIndex_ItemId", "ItemId"), collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<AssetIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Number", column => column.Nullable().WithLength(64))
            .Column<string>("Name", column => column.Nullable().WithLength(255))
            .Column<string>("AssetTypeId", column => column.Nullable().WithLength(26))
            .Column<string>("OwnerKind", column => column.Nullable().WithLength(20))
            .Column<string>("OwnerId", column => column.Nullable().WithLength(64))
            .Column<string>("ParentAssetId", column => column.Nullable().WithLength(26))
            .Column<string>("Status", column => column.Nullable().WithLength(20))
            .Column<string>("SerialNumber", column => column.Nullable().WithLength(128)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AssetIndex>(table =>
        {
            table.CreateIndex("IDX_AssetIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_AssetIndex_Number", "Number");
            table.CreateIndex("IDX_AssetIndex_Type", "AssetTypeId", "Status");
            table.CreateIndex("IDX_AssetIndex_Owner", "OwnerKind", "OwnerId");
            table.CreateIndex("IDX_AssetIndex_Parent", "ParentAssetId");
            table.CreateIndex("IDX_AssetIndex_Serial", "SerialNumber");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<AssetMeterReadingIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("AssetId", column => column.Nullable().WithLength(26))
            .Column<string>("Meter", column => column.Nullable().WithLength(64))
            .Column<DateTime>("Utc"),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AssetMeterReadingIndex>(table =>
        {
            table.CreateIndex("IDX_AssetMeterReadingIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_AssetMeterReadingIndex_Asset", "AssetId", "Meter", "Utc");
        }, collection: collection);

        await CreateCmdbAsync(schemaBuilder);
    }

    /// <summary>
    /// Adds what assets as configuration items need: the life cycle state and warranty end on the asset index, and the
    /// external key table. <see cref="CreateAsync"/> runs it for a new tenant; the migration runs it for a tenant made
    /// before.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task that completes when the columns and table exist.</returns>
    public static async Task CreateCmdbAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = AssetsConstants.CollectionName;

        await schemaBuilder.AlterIndexTableAsync<AssetIndex>(table =>
        {
            table.AddColumn<string>("LifecycleState", column => column.Nullable().WithLength(20));
            table.AddColumn<int>("WarrantyEndDay", column => column.Nullable());
        }, collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AssetIndex>(table =>
        {
            table.CreateIndex("IDX_AssetIndex_Lifecycle", "OwnerKind", "OwnerId", "AssetTypeId", "LifecycleState");
            table.CreateIndex("IDX_AssetIndex_WarrantyEnd", "WarrantyEndDay");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<AssetExternalKeyIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Source", column => column.WithLength(64))
            .Column<string>("Key", column => column.WithLength(255)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<AssetExternalKeyIndex>(table =>
        {
            table.CreateIndex("IDX_AssetExternalKeyIndex_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_AssetExternalKeyIndex_Key", "Source", "Key", "DocumentId");
        }, collection: collection);
    }

    /// <summary>
    /// Creates the software license tables.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task that completes when the tables exist.</returns>
    public static async Task CreateSoftwareAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        const string collection = AssetsConstants.CollectionName;

        await schemaBuilder.CreateMapIndexTableAsync<SoftwareLicenseIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Number", column => column.Nullable().WithLength(64))
            .Column<string>("Product", column => column.Nullable().WithLength(255))
            .Column<string>("AccountId", column => column.Nullable().WithLength(64))
            .Column<int>("ExpiresDay", column => column.Nullable()),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<SoftwareLicenseIndex>(table =>
        {
            table.CreateIndex("IDX_SoftwareLicenseIndex_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_SoftwareLicenseIndex_Product", "Product", "DocumentId");
            table.CreateIndex("IDX_SoftwareLicenseIndex_Account", "AccountId", "DocumentId");
            table.CreateIndex("IDX_SoftwareLicenseIndex_Expires", "ExpiresDay", "DocumentId");
        }, collection: collection);

        await schemaBuilder.CreateMapIndexTableAsync<SoftwareLicenseAssetIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("AssetId", column => column.WithLength(26)),
            collection: collection);

        await schemaBuilder.AlterIndexTableAsync<SoftwareLicenseAssetIndex>(table =>
        {
            table.CreateIndex("IDX_SoftwareLicenseAssetIndex_ItemId", "ItemId", "DocumentId");
            table.CreateIndex("IDX_SoftwareLicenseAssetIndex_Asset", "AssetId", "DocumentId");
        }, collection: collection);
    }
}
