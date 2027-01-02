namespace CrestApps.OrchardCore.Inventory.Procurement;

internal sealed class DeliverPurchaseRequisitionTaskSchema : ProcurementTaskSchema
{
    public override string Name => nameof(DeliverPurchaseRequisitionTask);

    protected override string DisplayText => "Deliver Purchase Requisition";

    protected override string Description => "Delivers the units a purchase requisition holds for its demand, for items that are not serialized.";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused"];
}
