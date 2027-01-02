using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>Starts when a capacity profile is added, changed or removed. Input: CapacityProfileId, StaffMemberId, Source, Change.</summary>
public sealed class CapacityProfileChangedEvent(IStringLocalizer<CapacityProfileChangedEvent> stringLocalizer) : ResourcePlanningEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(CapacityProfileChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Capacity Profile Changed"];
}
