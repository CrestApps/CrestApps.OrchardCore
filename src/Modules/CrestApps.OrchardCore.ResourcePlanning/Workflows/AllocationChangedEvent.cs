using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>Starts when an allocation is moved, resized, reassigned or confirmed. Input: the allocation's fields and PreviousKind, PreviousStaffMemberId.</summary>
public sealed class AllocationChangedEvent(IStringLocalizer<AllocationChangedEvent> stringLocalizer) : ResourcePlanningEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AllocationChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Allocation Changed"];
}
