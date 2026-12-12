using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

public sealed class StockReservationIndex : CatalogItemIndex
{
    public string StockItemId { get; set; }

    public string OrderId { get; set; }

    /// <summary>
    /// Gets or sets the demand the units are held for, as <c>Kind:Id</c>.
    /// </summary>
    public string Demand { get; set; }

    public StockReservationStatus Status { get; set; }

    public DateTime ExpiresUtc { get; set; }
}

public sealed class StockReservationIndexProvider : IndexProvider<StockReservation>
{
    public StockReservationIndexProvider()
    {
        CollectionName = InventoryConstants.CollectionName;
    }

    public override void Describe(DescribeContext<StockReservation> context)
    {
        context.For<StockReservationIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(reservation => new StockReservationIndex
            {
                ItemId = reservation.ItemId,
                StockItemId = reservation.StockItemId,
                OrderId = reservation.OrderId,
                Demand = reservation.Demand,
                Status = reservation.Status,
                ExpiresUtc = reservation.ExpiresUtc,
            });
    }
}
