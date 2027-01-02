using CrestApps.OrchardCore.WorkOrders.Models;

namespace CrestApps.OrchardCore.WorkOrders.Services;

/// <summary>
/// Checks that the records a new work order names by id exist, for a caller that only has their ids, such as the API.
/// Each feature that owns such records adds its own check.
/// </summary>
public interface IWorkOrderReferenceCheck
{
    /// <summary>
    /// Checks the records a work order names.
    /// </summary>
    /// <param name="workOrder">The work order.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Why it is refused; empty when every record this check knows exists.</returns>
    Task<IReadOnlyList<string>> CheckAsync(WorkOrder workOrder, CancellationToken cancellationToken = default);
}
