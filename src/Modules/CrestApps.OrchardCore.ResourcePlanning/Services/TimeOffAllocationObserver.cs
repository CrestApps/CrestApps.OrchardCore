using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// Looks again at a person's confirmed allocations when their time off is approved or cancelled (plan M12 D): the days
/// the time off takes now over capacity mark their allocations as conflicts and raise Overallocation Detected; cancelled
/// time off clears them.
/// </summary>
internal sealed class TimeOffAllocationObserver : ITimeOffRequestObserver
{
    private readonly IAllocationService _allocations;

    public TimeOffAllocationObserver(IAllocationService allocations)
    {
        _allocations = allocations;
    }

    public async Task ChangedAsync(TimeOffRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrEmpty(request.WorkerId) || request.Status is not (TimeOffRequestStatus.Approved or TimeOffRequestStatus.Canceled))
        {
            return;
        }

        await _allocations.ReevaluateAsync(request.WorkerId, request.StartDate, request.EndDate, cancellationToken);
    }
}
