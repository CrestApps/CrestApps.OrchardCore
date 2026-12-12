using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Assets.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Indexes asset types by name and category.
/// </summary>
public sealed class AssetTypeIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the category.
    /// </summary>
    public string Category { get; set; }
}

/// <summary>
/// Indexes assets by number, name, type, owner, parent, state and serial number.
/// </summary>
public sealed class AssetIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the asset number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the type.
    /// </summary>
    public string AssetTypeId { get; set; }

    /// <summary>
    /// Gets or sets who owns it.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the customer or company that owns it.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the parent asset.
    /// </summary>
    public string ParentAssetId { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the serial number.
    /// </summary>
    public string SerialNumber { get; set; }

    /// <summary>
    /// Gets or sets the life cycle state, or <see langword="null"/>.
    /// </summary>
    public string LifecycleState { get; set; }

    /// <summary>
    /// Gets or sets the warranty's last day as a number such as 20261120, or <see langword="null"/>.
    /// </summary>
    public int? WarrantyEndDay { get; set; }
}

/// <summary>
/// One row per key another system knows an asset by, so a discovered device finds its asset.
/// </summary>
public sealed class AssetExternalKeyIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the system.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the key in that system.
    /// </summary>
    public string Key { get; set; }
}

/// <summary>
/// Indexes software licenses by number, product, account and expiry.
/// </summary>
public sealed class SoftwareLicenseIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the product.
    /// </summary>
    public string Product { get; set; }

    /// <summary>
    /// Gets or sets the account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the last valid day as a number such as 20261120, or <see langword="null"/>.
    /// </summary>
    public int? ExpiresDay { get; set; }
}

/// <summary>
/// One row per asset a software license is installed on.
/// </summary>
public sealed class SoftwareLicenseAssetIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the asset.
    /// </summary>
    public string AssetId { get; set; }
}

/// <summary>
/// Writes dates as the day numbers the asset indexes keep, such as 20261120.
/// </summary>
public static class AssetDayNumbers
{
    /// <summary>
    /// Gets a day's number.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns>The number, or <see langword="null"/>.</returns>
    public static int? Of(DateOnly? date)
        => date is { } day ? (day.Year * 10_000) + (day.Month * 100) + day.Day : null;
}

/// <summary>
/// Indexes meter readings by asset, meter and time.
/// </summary>
public sealed class AssetMeterReadingIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the asset.
    /// </summary>
    public string AssetId { get; set; }

    /// <summary>
    /// Gets or sets the meter.
    /// </summary>
    public string Meter { get; set; }

    /// <summary>
    /// Gets or sets when it was read.
    /// </summary>
    public DateTime Utc { get; set; }
}

/// <summary>
/// Maps asset types.
/// </summary>
public sealed class AssetTypeIndexProvider : IndexProvider<AssetType>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssetTypeIndexProvider"/> class.
    /// </summary>
    public AssetTypeIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AssetType> context)
    {
        context.For<AssetTypeIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new AssetTypeIndex { ItemId = item.ItemId, Name = item.Name, Category = item.Category.ToString() });
    }
}

/// <summary>
/// Maps assets.
/// </summary>
public sealed class AssetIndexProvider : IndexProvider<Asset>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssetIndexProvider"/> class.
    /// </summary>
    public AssetIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Asset> context)
    {
        context.For<AssetIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new AssetIndex
            {
                ItemId = item.ItemId,
                Number = item.Number,
                Name = item.Name,
                AssetTypeId = item.AssetTypeId,
                OwnerKind = item.OwnerKind.ToString(),
                OwnerId = item.OwnerId,
                ParentAssetId = item.ParentAssetId,
                Status = item.Status.ToString(),
                SerialNumber = item.SerialNumber,
                LifecycleState = item.LifecycleState?.ToString(),
                WarrantyEndDay = AssetDayNumbers.Of(item.Warranty?.EndDate),
            });
    }
}

/// <summary>
/// Maps each external key of an asset to an <see cref="AssetExternalKeyIndex"/> row.
/// </summary>
public sealed class AssetExternalKeyIndexProvider : IndexProvider<Asset>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssetExternalKeyIndexProvider"/> class.
    /// </summary>
    public AssetExternalKeyIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Asset> context)
    {
        context.For<AssetExternalKeyIndex>()
            .ExclusiveToDocumentType()
            .Map(item => (item.ExternalKeys ?? [])
                .Where(key => !string.IsNullOrWhiteSpace(key?.Source) && !string.IsNullOrWhiteSpace(key.Key))
                .Select(key => new AssetExternalKeyIndex { ItemId = item.ItemId, Source = key.Source, Key = key.Key }));
    }
}

/// <summary>
/// Maps software licenses.
/// </summary>
public sealed class SoftwareLicenseIndexProvider : IndexProvider<SoftwareLicense>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseIndexProvider"/> class.
    /// </summary>
    public SoftwareLicenseIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<SoftwareLicense> context)
    {
        context.For<SoftwareLicenseIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new SoftwareLicenseIndex
            {
                ItemId = item.ItemId,
                Number = item.Number,
                Product = item.Product,
                AccountId = item.AccountId,
                ExpiresDay = AssetDayNumbers.Of(item.ExpiresOn),
            });
    }
}

/// <summary>
/// Maps each asset a software license is installed on to a <see cref="SoftwareLicenseAssetIndex"/> row.
/// </summary>
public sealed class SoftwareLicenseAssetIndexProvider : IndexProvider<SoftwareLicense>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseAssetIndexProvider"/> class.
    /// </summary>
    public SoftwareLicenseAssetIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<SoftwareLicense> context)
    {
        context.For<SoftwareLicenseAssetIndex>()
            .ExclusiveToDocumentType()
            .Map(item => (item.AssetIds ?? [])
                .Where(id => !string.IsNullOrEmpty(id))
                .Distinct(StringComparer.Ordinal)
                .Select(id => new SoftwareLicenseAssetIndex { ItemId = item.ItemId, AssetId = id }));
    }
}

/// <summary>
/// Maps meter readings.
/// </summary>
public sealed class AssetMeterReadingIndexProvider : IndexProvider<AssetMeterReading>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssetMeterReadingIndexProvider"/> class.
    /// </summary>
    public AssetMeterReadingIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AssetMeterReading> context)
    {
        context.For<AssetMeterReadingIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new AssetMeterReadingIndex { ItemId = item.ItemId, AssetId = item.AssetId, Meter = item.Meter, Utc = item.Utc });
    }
}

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
