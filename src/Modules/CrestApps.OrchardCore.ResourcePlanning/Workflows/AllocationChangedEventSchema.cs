namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

internal sealed class AllocationChangedEventSchema : ResourcePlanningEventSchema
{
    public override string Name => nameof(AllocationChangedEvent);

    protected override string DisplayText => "Allocation Changed";

    protected override string Description => "Starts when an allocation is moved, resized, reassigned or confirmed. Input: the allocation's fields and PreviousKind, PreviousStaffMemberId and PreviousStartDate.";
}
