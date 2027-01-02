using System.Globalization;
using CrestApps.OrchardCore.ResourcePlanning.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// The input the allocation events start workflows with: ids and the fields that describe the booking.
/// </summary>
internal static class AllocationWorkflowInput
{
    public static Dictionary<string, object> Of(Allocation allocation)
        => new()
        {
            ["AllocationId"] = allocation.ItemId,
            ["StaffMemberId"] = allocation.StaffMemberId,
            ["WorkRoleId"] = allocation.WorkRoleId,
            ["WorkItem"] = allocation.WorkItem.IsEmpty ? null : allocation.WorkItem.ToString(),
            ["Kind"] = allocation.Kind.ToString(),
            ["Status"] = allocation.Status.ToString(),
            ["StartDate"] = allocation.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["EndDate"] = allocation.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["MinutesPerDay"] = allocation.MinutesPerDay,
            ["TotalMinutes"] = allocation.TotalMinutes,
        };
}
