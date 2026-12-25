using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;

/// <summary>
/// Gives the capacity service the booked demand of the people of a request, such as their allocations.
/// </summary>
public interface ICapacityDemandSource
{
    /// <summary>
    /// Gets the demand of the people of a request that overlaps its range.
    /// </summary>
    /// <param name="context">The people and the range.</param>
    /// <param name="options">What the request counts.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Each demand, with the staff member it is on.</returns>
    Task<IReadOnlyList<(string StaffMemberId, CapacityDemand Demand)>> GetDemandsAsync(CapacityInputContext context, CapacityOptions options, CancellationToken cancellationToken = default);
}
