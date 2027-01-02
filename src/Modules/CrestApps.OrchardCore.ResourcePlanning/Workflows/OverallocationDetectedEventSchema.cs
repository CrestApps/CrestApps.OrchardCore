namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

internal sealed class OverallocationDetectedEventSchema : ResourcePlanningEventSchema
{
    public override string Name => nameof(OverallocationDetectedEvent);

    protected override string DisplayText => "Overallocation Detected";

    protected override string Description => "Starts when a person's confirmed hours go over their capacity: a booking with an override, or approved time off. Input: StaffMemberId, Dates and AllocationIds.";
}
