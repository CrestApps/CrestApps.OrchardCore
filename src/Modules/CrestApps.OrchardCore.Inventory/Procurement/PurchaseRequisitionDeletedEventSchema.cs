using CrestApps.OrchardCore.Inventory.Core;

namespace CrestApps.OrchardCore.Inventory.Procurement;

internal sealed class PurchaseRequisitionDeletedEventSchema : ProcurementEventSchema
{
    public override string Name => InventoryConstants.Events.PurchaseRequisitionDeleted;

    protected override string DisplayText => "Purchase Requisition Deleted";

    protected override string Description => "Starts when a draft purchase requisition is deleted. " + RequisitionInput;
}
