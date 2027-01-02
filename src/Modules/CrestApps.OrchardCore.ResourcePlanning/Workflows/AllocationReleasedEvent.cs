using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>Starts when an allocation is released. Input: the allocation's fields and ReleaseReason.</summary>
public sealed class AllocationReleasedEvent(IStringLocalizer<AllocationReleasedEvent> stringLocalizer) : ResourcePlanningEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AllocationReleasedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Allocation Released"];
}
