using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// With the Workforce Time Clock on, approving a worker's timesheet approves the same period of their time (decision
/// D-12: one approval per person and period, no second timesheet record). A period that waits for its approval request
/// is skipped: the request's approvers decide it, through every stage of its policy.
/// </summary>
internal sealed class WorkforceTimesheetApprovalObserver : ITimesheetObserver
{
    private readonly IStaffMemberManager _staff;
    private readonly ITimeApprovalService _approvals;
    private readonly ILogger _logger;

    public WorkforceTimesheetApprovalObserver(IStaffMemberManager staff, ITimeApprovalService approvals, ILogger<WorkforceTimesheetApprovalObserver> logger)
    {
        _staff = staff;
        _approvals = approvals;
        _logger = logger;
    }

    public async Task ApprovedAsync(Timesheet timesheet, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(timesheet);

        // A worker without a login has no Time Tracker time to approve.
        if (string.IsNullOrEmpty(timesheet.WorkerId)
            || await _staff.FindByIdAsync(timesheet.WorkerId, cancellationToken) is not { UserId.Length: > 0 } worker)
        {
            return;
        }

        var result = await _approvals.ApprovePeriodAsync(worker.UserId, timesheet.PeriodStart, timesheet.PeriodEnd, TimeApprovalSources.Timesheet, actor, cancellationToken);

        if (string.Equals(result.Code, TimeApprovalErrors.RequestPending, StringComparison.Ordinal))
        {
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("The time of the period of timesheet '{TimesheetId}' waits for its approval request '{RequestId}', so the timesheet doesn't approve it.", timesheet.ItemId, result.Approval?.ApprovalRequestId);
            }

            return;
        }

        if (!result.Succeeded)
        {
            _logger.LogWarning("The time of the period of timesheet '{TimesheetId}' could not be approved: {Code}", timesheet.ItemId, result.Code);
        }
    }
}
