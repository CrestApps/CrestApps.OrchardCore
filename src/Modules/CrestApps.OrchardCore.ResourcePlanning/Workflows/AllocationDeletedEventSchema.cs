namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

internal sealed class AllocationDeletedEventSchema : ResourcePlanningEventSchema
{
    public override string Name => nameof(AllocationDeletedEvent);

    protected override string DisplayText => "Allocation Deleted";

    protected override string Description => "Starts when an allocation is deleted. Input: the allocation's fields.";
}
