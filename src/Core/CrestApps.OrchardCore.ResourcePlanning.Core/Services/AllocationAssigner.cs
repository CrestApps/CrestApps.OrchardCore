using System.Security.Claims;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Staff.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Services;

/// <summary>
/// Gives the work of an allocation to the person it books, through the source the work comes from.
/// </summary>
public sealed class AllocationAssigner
{
    private readonly IWorkItemDirectory _workItems;
    private readonly IStaffDirectory _staff;

    /// <summary>
    /// Initializes a new instance of the <see cref="AllocationAssigner"/> class.
    /// </summary>
    /// <param name="workItems">The work items of every source.</param>
    /// <param name="staff">The staff directory.</param>
    public AllocationAssigner(
        IWorkItemDirectory workItems,
        IStaffDirectory staff)
    {
        _workItems = workItems;
        _staff = staff;
    }

    /// <summary>
    /// Gives the allocation's work to its person. A refusal doesn't undo the booking.
    /// </summary>
    /// <param name="allocation">The allocation.</param>
    /// <param name="actor">Who assigns, or <see langword="null"/> for the site itself.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Why the work wasn't assigned; empty when it was, or when there is nothing to assign.</returns>
    public async Task<IReadOnlyList<string>> AssignAsync(Allocation allocation, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
    {
        if (allocation.WorkItem.IsEmpty || string.IsNullOrEmpty(allocation.StaffMemberId))
        {
            return [];
        }

        var member = (await _staff.GetAsync([allocation.StaffMemberId], cancellationToken)).GetValueOrDefault(allocation.StaffMemberId);
        var result = await _workItems.AssignAsync(allocation.WorkItem, new WorkItemPerson(allocation.StaffMemberId, member?.UserId), actor, cancellationToken);

        return result.Succeeded ? [] : [.. result.Errors];
    }
}
