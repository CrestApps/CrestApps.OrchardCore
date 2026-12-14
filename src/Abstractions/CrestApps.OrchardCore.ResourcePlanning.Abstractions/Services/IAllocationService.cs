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

/// <summary>
/// An allocation to book, or the allocation as a change should leave it.
/// </summary>
public sealed record AllocationRequest
{
    /// <summary>Gets or sets the work, or an empty reference.</summary>
    public RecordRef WorkItem { get; set; }

    /// <summary>Gets or sets the staff member, or <see langword="null"/> for a work role.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the work role, or <see langword="null"/>.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the first date.</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>Gets or sets the last date.</summary>
    public DateOnly EndDate { get; set; }

    /// <summary>Gets or sets the minutes of each working day, or <see langword="null"/>.</summary>
    public int? MinutesPerDay { get; set; }

    /// <summary>Gets or sets the minutes over the range, or <see langword="null"/>.</summary>
    public int? TotalMinutes { get; set; }

    /// <summary>Gets or sets how firmly the hours are booked.</summary>
    public AllocationKind Kind { get; set; }

    /// <summary>Gets or sets why a hard booking may take the person over capacity.</summary>
    public string OverrideReason { get; set; }

    /// <summary>Gets or sets a note.</summary>
    public string Notes { get; set; }

    /// <summary>Gets or sets a key that makes booking again return the first booking.</summary>
    public string IdempotencyKey { get; set; }

    /// <summary>
    /// Gets or sets whether the work is given to the person through its source too, such as when a role demand is
    /// filled.
    /// </summary>
    public bool AssignWorkItem { get; set; }
}

/// <summary>
/// What became of an allocation command.
/// </summary>
public sealed class AllocationResult
{
    /// <summary>Gets the allocation as saved.</summary>
    public Allocation Allocation { get; init; }

    /// <summary>Gets why it was refused; empty when it succeeded.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Gets the dates the person is over capacity on with the booking.</summary>
    public IReadOnlyList<DateOnly> OverallocatedDates { get; init; } = [];

    /// <summary>Gets whether it was refused only for want of an override (the permission or a reason).</summary>
    public bool RequiresOverride { get; init; }

    /// <summary>Gets what went wrong giving the work to the person, after the booking was saved.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Gets whether it succeeded.</summary>
    public bool Succeeded => Errors.Count == 0 && Allocation is not null;
}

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
