using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>Starts when an allocation is deleted. Input: the allocation's fields.</summary>
public sealed class AllocationDeletedEvent(IStringLocalizer<AllocationDeletedEvent> stringLocalizer) : ResourcePlanningEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AllocationDeletedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Allocation Deleted"];
}
