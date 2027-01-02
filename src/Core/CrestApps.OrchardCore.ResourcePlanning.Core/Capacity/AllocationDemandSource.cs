using CrestApps.OrchardCore.ResourcePlanning.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;

/// <summary>
/// The active allocations of the people of a capacity request, as their demand. An allocation that reaches outside the
/// range is read whole, so a total spread over its whole range is shared out as it should be.
/// </summary>
public sealed class AllocationDemandSource : ICapacityDemandSource
{
    private readonly AllocationStore _allocations;

    /// <summary>
    /// Initializes a new instance of the <see cref="AllocationDemandSource"/> class.
    /// </summary>
    /// <param name="allocations">The allocations.</param>
    public AllocationDemandSource(AllocationStore allocations)
    {
        _allocations = allocations;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<(string StaffMemberId, CapacityDemand Demand)>> GetDemandsAsync(CapacityInputContext context, CapacityOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var excluded = options?.ExcludedAllocationIds ?? [];

        return [.. (await _allocations.ListActiveAsync([.. context.People.Select(person => person.StaffMemberId)], context.From, context.To, cancellationToken))
            .Where(allocation => !excluded.Contains(allocation.ItemId, StringComparer.Ordinal))
            .Select(allocation => (allocation.StaffMemberId, allocation.ToDemand()))];
    }
}
