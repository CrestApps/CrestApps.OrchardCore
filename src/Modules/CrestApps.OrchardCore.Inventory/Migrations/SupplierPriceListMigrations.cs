using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Inventory.Migrations;

/// <summary>
/// Creates the tables supplier price lists are found by: one row per list, and one per product a list prices.
/// </summary>
internal sealed class SupplierPriceListMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<SupplierPriceListIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("SupplierAccountId", column => column.Nullable().WithLength(26))
            .Column<string>("Currency", column => column.Nullable().WithLength(3)),
            collection: InventoryConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<SupplierPriceListIndex>(table =>
        {
            table.CreateIndex("IDX_SupplierPriceListIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_SupplierPriceListIndex_Supplier", "SupplierAccountId");
        }, collection: InventoryConstants.CollectionName);

        await SchemaBuilder.CreateMapIndexTableAsync<SupplierPriceIndex>(table => table
            .Column<string>("SupplierAccountId", column => column.Nullable().WithLength(26))
            .Column<string>("ProductId", column => column.Nullable().WithLength(26)),
            collection: InventoryConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<SupplierPriceIndex>(table =>
            table.CreateIndex("IDX_SupplierPriceIndex_Product", "ProductId", "DocumentId"),
            collection: InventoryConstants.CollectionName);

        return 1;
    }
}
