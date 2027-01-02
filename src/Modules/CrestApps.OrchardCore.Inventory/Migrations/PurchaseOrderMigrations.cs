using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Inventory.Migrations;

/// <summary>
/// Creates the table purchase orders are found by.
/// </summary>
internal sealed class PurchaseOrderMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public PurchaseOrderMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<PurchaseOrderIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Number", column => column.WithLength(32))
            .Column<string>("NormalizedSupplier", column => column.Nullable().WithLength(255))
            .Column<int>("Status")
            .Column<string>("LocationId", column => column.Nullable().WithLength(26))
            .Column<DateTime?>("ExpectedUtc", column => column.Nullable())
            .Column<DateTime>("CreatedUtc"),
            collection: InventoryConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<PurchaseOrderIndex>(table =>
        {
            table.CreateIndex("IDX_PurchaseOrderIndex_Status", "Status", "CreatedUtc");
            table.CreateIndex("IDX_PurchaseOrderIndex_Number", "Number");
        }, collection: InventoryConstants.CollectionName);

        await CreateReportIndexAsync();
        await CreateLineIndexAsync();

        return 3;
    }

    /// <summary>
    /// Adds the index reports read purchase orders through, newest first by <c>CreatedUtc</c> a page at a time, so each
    /// page and each date range is found by seeking.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await CreateReportIndexAsync();

        return 2;
    }

    /// <summary>
    /// Adds the index of an order's lines, so an order is found by what is on it and the stock on its way can be read.
    /// Orders saved before this step are indexed again by the <see cref="PurchaseOrderLinesStep"/>.
    /// </summary>
    /// <returns>The migration version number.</returns>
    public async Task<int> UpdateFrom2Async()
    {
        await CreateLineIndexAsync();

        await _steps.RequestAtActivationAsync(PurchaseOrderLinesStep.StepName);

        return 3;
    }

    private async Task CreateLineIndexAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<PurchaseOrderLineIndex>(table => table
            .Column<string>("PurchaseOrderId", column => column.WithLength(26))
            .Column<string>("StockItemId", column => column.Nullable().WithLength(26))
            .Column<string>("NormalizedSku", column => column.Nullable().WithLength(255))
            .Column<string>("NormalizedTitle", column => column.Nullable().WithLength(255))
            .Column<int>("Incoming"),
            collection: InventoryConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<PurchaseOrderLineIndex>(table =>
        {
            table.CreateIndex("IDX_PurchaseOrderLineIndex_StockItemId", "StockItemId", "Incoming");
            table.CreateIndex("IDX_PurchaseOrderLineIndex_PurchaseOrderId", "PurchaseOrderId");
        }, collection: InventoryConstants.CollectionName);
    }

    private Task<bool> CreateReportIndexAsync()
    {
        return IndexTableIndexCreation.CreateIfMissingAsync<PurchaseOrderIndex>(
            SchemaBuilder,
            "IDX_PurchaseOrderIndex_Report",
            InventoryConstants.CollectionName,
            "CreatedUtc", "Id");
    }
}
