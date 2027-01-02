using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// The commands of allocations (plan M12 F): book, change (move, resize, reassign, confirm), release, release the
/// allocations of work that was cancelled or done, and look again at a person's allocations after their capacity
/// changed. Each command on a person runs under their lock, re-reads, and tells the observers after saving.
/// </summary>
public interface IAllocationService
{
    /// <summary>
    /// Books hours. A hard booking that takes the person over capacity on any date needs
    /// <see cref="ResourcePlanningPermissions.OverrideOverallocation"/> and a reason; booking again with the same
    /// idempotency key returns the first booking.
    /// </summary>
    /// <param name="request">What to book.</param>
    /// <param name="actor">Who books it, or <see langword="null"/> for the site itself (a workflow task), which no permission limits.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The allocation, or why it was refused.</returns>
    Task<AllocationResult> BookAsync(AllocationRequest request, ClaimsPrincipal actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes an active allocation: its person or role, dates, minutes or kind, with the same over-capacity rule.
    /// </summary>
    /// <param name="allocationId">The allocation.</param>
    /// <param name="change">The allocation as it should be.</param>
    /// <param name="actor">Who changes it, or <see langword="null"/> for the site itself.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The allocation, or why it was refused.</returns>
    Task<AllocationResult> ChangeAsync(string allocationId, AllocationRequest change, ClaimsPrincipal actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases an allocation: it no longer books time.
    /// </summary>
    /// <param name="allocationId">The allocation.</param>
    /// <param name="reason">Why, or <see langword="null"/>.</param>
    /// <param name="actor">Who releases it, or <see langword="null"/> for the site itself.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The allocation, or why it was refused.</returns>
    Task<AllocationResult> ReleaseAsync(string allocationId, string reason, ClaimsPrincipal actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases every active allocation of a piece of work, such as when it is cancelled or done. Work item sources call
    /// it from their module's observers.
    /// </summary>
    /// <param name="workItem">The work.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many allocations were released.</returns>
    Task<int> ReleaseForWorkItemAsync(RecordRef workItem, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Looks again at a person's hard allocations over a range after their capacity changed (approved time off, an
    /// absence): marks the allocations on dates now over capacity as conflicts and tells the observers.
    /// </summary>
    /// <param name="staffMemberId">The person.</param>
    /// <param name="from">The first date.</param>
    /// <param name="to">The last date.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The dates now over capacity.</returns>
    Task<IReadOnlyList<DateOnly>> ReevaluateAsync(string staffMemberId, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds an allocation.
    /// </summary>
    /// <param name="allocationId">The allocation.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The allocation, or <see langword="null"/>.</returns>
    Task<Allocation> FindAsync(string allocationId, CancellationToken cancellationToken = default);
}
