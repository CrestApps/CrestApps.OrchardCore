using System.Globalization;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// With the Workforce Time Clock on, approving a worker's timesheet approves the same period of their time (decision
/// D-12: one approval per person and period, no second timesheet record). Submitted time that waits for its approval
/// request is skipped: the request's approvers decide it, through every stage of its policy. Whoever approved the
/// timesheet is told when its time wasn't approved.
/// </summary>
internal sealed class WorkforceTimesheetApprovalObserver : ITimesheetObserver
{
    private readonly IStaffMemberManager _staff;
    private readonly ITimeApprovalService _approvals;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly INotifier _notifier;
    private readonly ILogger _logger;

    internal readonly IHtmlLocalizer H;

    public WorkforceTimesheetApprovalObserver(
        IStaffMemberManager staff,
        ITimeApprovalService approvals,
        IHttpContextAccessor httpContextAccessor,
        INotifier notifier,
        ILogger<WorkforceTimesheetApprovalObserver> logger,
        IHtmlLocalizer<WorkforceTimesheetApprovalObserver> htmlLocalizer)
    {
        _staff = staff;
        _approvals = approvals;
        _httpContextAccessor = httpContextAccessor;
        _notifier = notifier;
        _logger = logger;
        H = htmlLocalizer;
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

        if (result.Succeeded)
        {
            return;
        }

        // Background work, such as a workflow, has nobody to tell.
        if (_httpContextAccessor.HttpContext is not null)
        {
            await _notifier.WarningAsync(H["The time of {0} from {1} to {2} wasn't approved with the timesheet: {3}", worker.DisplayName, timesheet.PeriodStart.ToString("d", CultureInfo.CurrentCulture), timesheet.PeriodEnd.ToString("d", CultureInfo.CurrentCulture), string.Join(' ', result.Errors)]);
        }

        if (string.Equals(result.Code, TimeApprovalErrors.RequestPending, StringComparison.Ordinal))
        {
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("The time of the period of timesheet '{TimesheetId}' waits for its approval request '{RequestId}', so the timesheet doesn't approve it.", timesheet.ItemId, result.Approval?.ApprovalRequestId);
            }

            return;
        }

        _logger.LogWarning("The time of the period of timesheet '{TimesheetId}' could not be approved: {Code}", timesheet.ItemId, result.Code);
    }
}
