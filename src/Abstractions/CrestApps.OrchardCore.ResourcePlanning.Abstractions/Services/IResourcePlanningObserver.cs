using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// Hears about allocations after each change is saved, such as to start workflows. Register one with
/// <c>services.AddResourcePlanningObserver&lt;T&gt;()</c>.
/// </summary>
public interface IResourcePlanningObserver
{
    /// <summary>
    /// Called after hours are booked.
    /// </summary>
    /// <param name="allocation">The allocation.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task AllocationBookedAsync(Allocation allocation, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an allocation is moved, resized, reassigned or confirmed.
    /// </summary>
    /// <param name="allocation">The allocation as it is now.</param>
    /// <param name="previous">A copy of it before.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task AllocationChangedAsync(Allocation allocation, Allocation previous, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an allocation is released.
    /// </summary>
    /// <param name="allocation">The allocation.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task AllocationReleasedAsync(Allocation allocation, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when a person's confirmed hours go over their capacity: a booking with an override, or a change of their
    /// capacity such as approved time off.
    /// </summary>
    /// <param name="staffMemberId">The person.</param>
    /// <param name="dates">The dates over capacity.</param>
    /// <param name="allocations">The allocations on those dates.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OverallocationDetectedAsync(string staffMemberId, IReadOnlyList<DateOnly> dates, IReadOnlyList<Allocation> allocations, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
