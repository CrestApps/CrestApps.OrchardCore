using CrestApps.OrchardCore.Inventory.Core;

namespace CrestApps.OrchardCore.Inventory.Procurement;

internal sealed class PurchaseRequisitionCreatedEventSchema : ProcurementEventSchema
{
    public override string Name => InventoryConstants.Events.PurchaseRequisitionCreated;

    protected override string DisplayText => "Purchase Requisition Created";

    protected override string Description => "Starts when a purchase requisition is created. " + RequisitionInput;
}
