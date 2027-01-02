namespace CrestApps.OrchardCore.Inventory.Procurement;

internal sealed class SubmitPurchaseRequisitionTaskSchema : ProcurementTaskSchema
{
    public override string Name => nameof(SubmitPurchaseRequisitionTask);

    protected override string DisplayText => "Submit Purchase Requisition";

    protected override string Description => "Sends a draft purchase requisition with lines to purchasing.";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused"];
}
