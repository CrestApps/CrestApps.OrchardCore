using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>Starts when a person's confirmed hours go over their capacity. Input: StaffMemberId, Dates, AllocationIds.</summary>
public sealed class OverallocationDetectedEvent(IStringLocalizer<OverallocationDetectedEvent> stringLocalizer) : ResourcePlanningEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(OverallocationDetectedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Overallocation Detected"];
}
