namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

internal sealed class AllocationBookedEventSchema : ResourcePlanningEventSchema
{
    public override string Name => nameof(AllocationBookedEvent);

    protected override string DisplayText => "Allocation Booked";

    protected override string Description => "Starts when hours are booked. Input: AllocationId, StaffMemberId, WorkRoleId, WorkItem, Kind, Status, StartDate, EndDate, MinutesPerDay and TotalMinutes.";
}
