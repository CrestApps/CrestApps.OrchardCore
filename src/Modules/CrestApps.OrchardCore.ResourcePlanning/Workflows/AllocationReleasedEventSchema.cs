namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

internal sealed class AllocationReleasedEventSchema : ResourcePlanningEventSchema
{
    public override string Name => nameof(AllocationReleasedEvent);

    protected override string DisplayText => "Allocation Released";

    protected override string Description => "Starts when an allocation is released, by a person or because its work was cancelled or done. Input: the allocation's fields and ReleaseReason.";
}
