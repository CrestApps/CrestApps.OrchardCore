namespace CrestApps.OrchardCore.Inventory.Procurement;

internal sealed class CreatePurchaseOrdersTaskSchema : ProcurementTaskSchema
{
    public override string Name => nameof(CreatePurchaseOrdersTask);

    protected override string DisplayText => "Create Purchase Orders From Requisitions";

    protected override string Description => "Turns the units still to order of submitted purchase requisitions into draft purchase orders, one per supplier; with no ids, every submitted requisition.";

    protected override IEnumerable<string> Outcomes => ["Done", "Nothing"];
}
