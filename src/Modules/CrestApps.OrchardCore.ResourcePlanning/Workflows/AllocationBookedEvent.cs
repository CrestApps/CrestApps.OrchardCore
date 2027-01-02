using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>Starts when hours are booked. Input: AllocationId, StaffMemberId, WorkRoleId, WorkItem, Kind, StartDate, EndDate.</summary>
public sealed class AllocationBookedEvent(IStringLocalizer<AllocationBookedEvent> stringLocalizer) : ResourcePlanningEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AllocationBookedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Allocation Booked"];
}
