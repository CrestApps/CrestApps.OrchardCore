using System.Globalization;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// Starts the allocation events once each change is saved.
/// </summary>
internal sealed class AllocationWorkflowObserver : IResourcePlanningObserver
{
    public Task AllocationBookedAsync(Allocation allocation, CancellationToken cancellationToken = default)
        => Trigger(nameof(AllocationBookedEvent), AllocationWorkflowInput.Of(allocation), allocation.ItemId);

    public Task AllocationChangedAsync(Allocation allocation, Allocation previous, CancellationToken cancellationToken = default)
    {
        var input = AllocationWorkflowInput.Of(allocation);

        input["PreviousKind"] = previous?.Kind.ToString();
        input["PreviousStaffMemberId"] = previous?.StaffMemberId;
        input["PreviousStartDate"] = previous?.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        return Trigger(nameof(AllocationChangedEvent), input, allocation.ItemId);
    }

    public Task AllocationReleasedAsync(Allocation allocation, CancellationToken cancellationToken = default)
    {
        var input = AllocationWorkflowInput.Of(allocation);

        input["ReleaseReason"] = allocation.ReleaseReason;

        return Trigger(nameof(AllocationReleasedEvent), input, allocation.ItemId);
    }

    public Task OverallocationDetectedAsync(string staffMemberId, IReadOnlyList<DateOnly> dates, IReadOnlyList<Allocation> allocations, CancellationToken cancellationToken = default)
        => Trigger(nameof(OverallocationDetectedEvent), new Dictionary<string, object>
        {
            ["StaffMemberId"] = staffMemberId,
            ["Dates"] = dates.Select(date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray(),
            ["AllocationIds"] = allocations.Select(allocation => allocation.ItemId).ToArray(),
        }, staffMemberId);

    private static Task Trigger(string eventName, Dictionary<string, object> input, string correlationId)
    {
        ResourcePlanningWorkflowTrigger.Trigger(eventName, input, correlationId);

        return Task.CompletedTask;
    }
}
