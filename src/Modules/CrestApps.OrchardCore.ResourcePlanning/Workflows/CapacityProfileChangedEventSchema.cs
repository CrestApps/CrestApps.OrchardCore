namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

internal sealed class CapacityProfileChangedEventSchema : ResourcePlanningEventSchema
{
    public override string Name => nameof(CapacityProfileChangedEvent);

    protected override string DisplayText => "Capacity Profile Changed";

    protected override string Description => "Starts when a capacity profile is added, changed or removed. Input: CapacityProfileId, StaffMemberId, Source and Change (Created, Updated or Deleted).";
}
