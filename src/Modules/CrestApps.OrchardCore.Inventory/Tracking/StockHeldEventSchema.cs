using CrestApps.OrchardCore.Inventory.Core;

namespace CrestApps.OrchardCore.Inventory.Tracking;

internal sealed class StockHeldEventSchema : ProcurementEventSchemaBase
{
    public override string Name => InventoryConstants.Events.StockHeld;

    protected override string DisplayText => "Stock Held";

    protected override string Description => "Starts when stock is held for a demand, such as a purchase requisition. Input: ReservationId, StockItemId, LocationId, Demand and Quantity.";
}
