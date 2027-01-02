using CrestApps.OrchardCore.Inventory.Core;

namespace CrestApps.OrchardCore.Inventory.Procurement;

internal sealed class PurchaseRequisitionUpdatedEventSchema : ProcurementEventSchema
{
    public override string Name => InventoryConstants.Events.PurchaseRequisitionUpdated;

    protected override string DisplayText => "Purchase Requisition Updated";

    protected override string Description => "Starts when a purchase requisition is changed. " + RequisitionInput;
}
