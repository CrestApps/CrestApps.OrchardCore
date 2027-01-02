using CrestApps.OrchardCore.Inventory.Core;

namespace CrestApps.OrchardCore.Inventory.Tracking;

internal sealed class StockHoldReleasedEventSchema : ProcurementEventSchemaBase
{
    public override string Name => InventoryConstants.Events.StockHoldReleased;

    protected override string DisplayText => "Stock Hold Released";

    protected override string Description => "Starts when stock held for a demand is let go. Input: ReservationId, StockItemId, LocationId, Demand and Quantity.";
}
