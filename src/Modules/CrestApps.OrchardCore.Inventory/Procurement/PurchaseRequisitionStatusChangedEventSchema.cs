using CrestApps.OrchardCore.Inventory.Core;

namespace CrestApps.OrchardCore.Inventory.Procurement;

internal sealed class PurchaseRequisitionStatusChangedEventSchema : ProcurementEventSchema
{
    public override string Name => InventoryConstants.Events.PurchaseRequisitionStatusChanged;

    protected override string DisplayText => "Purchase Requisition Status Changed";

    protected override string Description => "Starts when a purchase requisition is submitted, ordered, received, delivered or canceled. " + RequisitionInput;
}
