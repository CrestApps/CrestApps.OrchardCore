using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Services;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Inventory.Migrations;

/// <summary>
/// Creates the table serial numbers and lots are found by.
/// </summary>
internal sealed class TrackedUnitMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<TrackedUnitIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("StockItemId", column => column.WithLength(26))
            .Column<int>("Kind")
            .Column<string>("NormalizedNumber", column => column.Nullable().WithLength(SerialNumberText.MaxLength))
            .Column<int>("Status")
            .Column<string>("LocationId", column => column.Nullable().WithLength(26))
            .Column<string>("PurchaseOrderId", column => column.Nullable().WithLength(26))
            .Column<DateTime>("ReceivedUtc"),
            collection: InventoryConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<TrackedUnitIndex>(table =>
        {
            table.CreateIndex("IDX_TrackedUnitIndex_Number", "StockItemId", "Kind", "NormalizedNumber");
            table.CreateIndex("IDX_TrackedUnitIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_TrackedUnitIndex_Status", "Status", "ReceivedUtc");
            table.CreateIndex("IDX_TrackedUnitIndex_Lots", "StockItemId", "Kind", "LocationId", "Status");
            table.CreateIndex("IDX_TrackedUnitIndex_Report", "ReceivedUtc", "Id");
        }, collection: InventoryConstants.CollectionName);

        return 1;
    }
}
