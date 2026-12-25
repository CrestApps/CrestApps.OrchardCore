using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using OrchardCore.Data.Migration;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Inventory.Migrations;

/// <summary>
/// Creates the table purchase requisitions are found by.
/// </summary>
internal sealed class PurchaseRequisitionMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateMapIndexTableAsync<PurchaseRequisitionIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26))
            .Column<string>("Number", column => column.Nullable().WithLength(40))
            .Column<string>("NormalizedTitle", column => column.Nullable().WithLength(PurchaseRequisitionIndexProvider.TitleLength))
            .Column<int>("Status")
            .Column<string>("Demand", column => column.Nullable().WithLength(255))
            .Column<string>("AccountId", column => column.Nullable().WithLength(26))
            .Column<string>("OwnerId", column => column.Nullable().WithLength(26))
            .Column<DateTime>("CreatedUtc"),
            collection: InventoryConstants.CollectionName);

        await SchemaBuilder.AlterIndexTableAsync<PurchaseRequisitionIndex>(table =>
        {
            table.CreateIndex("IDX_PurchaseRequisitionIndex_Status", "Status", "CreatedUtc");
            table.CreateIndex("IDX_PurchaseRequisitionIndex_ItemId", "ItemId");
            table.CreateIndex("IDX_PurchaseRequisitionIndex_Number", "Number");
            table.CreateIndex("IDX_PurchaseRequisitionIndex_Demand", "Demand");
            table.CreateIndex("IDX_PurchaseRequisitionIndex_Owner", "OwnerId", "CreatedUtc");
            table.CreateIndex("IDX_PurchaseRequisitionIndex_Report", "CreatedUtc", "Id");
        }, collection: InventoryConstants.CollectionName);

        return 1;
    }
}
