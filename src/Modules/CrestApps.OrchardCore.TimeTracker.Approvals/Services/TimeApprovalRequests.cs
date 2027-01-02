using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Asks for the approval of a submitted period through Approvals, and withdraws the request when the period is recalled.
/// </summary>
internal sealed class TimeApprovalRequests
{
    private readonly IApprovalService _approvalService;
    private readonly IApprovalRequestManager _requests;
    private readonly TimeApprovalSubmission _submission;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalRequests"/> class.
    /// </summary>
    public TimeApprovalRequests(
        IApprovalService approvalService,
        IApprovalRequestManager requests,
        TimeApprovalSubmission submission,
        IStringLocalizer<TimeApprovalRequests> stringLocalizer)
    {
        _approvalService = approvalService;
        _requests = requests;
        _submission = submission;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the recall that is withdrawing the request of a submitted period, so the period's history says who and why;
    /// <see langword="null"/> when none is.
    /// </summary>
    public (string Actor, string Reason)? Recalling { get; private set; }

    /// <summary>
    /// Asks for the approval of a period.
    /// </summary>
    /// <param name="approval">The period.</param>
    /// <param name="entries">The period's time.</param>
    /// <param name="actor">Who submits it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The answer of Approvals.</returns>
    public async Task<ApprovalResult> RequestAsync(TimeApproval approval, IReadOnlyList<TimeEntry> entries, ClaimsPrincipal actor, CancellationToken cancellationToken = default)
    {
        // Approvals asks the type to fill the request (approvers from the approver sources) before it stores it.
        _submission.Approval = approval;
        _submission.Entries = entries;

        try
        {
            return await _approvalService.RequestAsync(new ApprovalSubmission
            {
                SubjectKind = TimeTrackerConstants.ApprovalSubjectKind,
                SubjectId = approval.ItemId,
                SubjectUrl = "~/Admin/time/approvals/" + approval.ItemId,
                SubjectUserIds = [approval.UserId],
                SubjectStaffMemberId = approval.StaffMemberId,
                Title = S["Time of {0}, {1} to {2}", approval.UserName ?? approval.UserId, approval.PeriodStart.ToString("d", CultureInfo.CurrentCulture), approval.PeriodEnd.ToString("d", CultureInfo.CurrentCulture)],
                Amount = Math.Round(approval.TotalMinutes / 60m, 2),
                SubjectVersion = TimeApprovalTime.Fingerprint(entries),
            }, actor, cancellationToken);
        }
        finally
        {
            _submission.Approval = null;
            _submission.Entries = [];
        }
    }

    /// <summary>
    /// Finds the request a submitted period waits for; an imported period may name none.
    /// </summary>
    /// <param name="approval">The approval.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The request, or <see langword="null"/>.</returns>
    public async Task<ApprovalRequest> FindAsync(TimeApproval approval, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(approval.ApprovalRequestId) ? null : await _requests.FindByIdAsync(approval.ApprovalRequestId, cancellationToken);

    /// <summary>
    /// Withdraws the request of a submitted period being recalled, which opens the period in the same save.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="actor">Who recalls the period.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether it was withdrawn; <see langword="false"/> when it is decided or being decided.</returns>
    public async Task<bool> WithdrawAsync(ApprovalRequest request, string actor, string reason, CancellationToken cancellationToken = default)
    {
        if (request.Status != ApprovalStatus.Pending)
        {
            return false;
        }

        Recalling = (actor, reason);

        try
        {
            return await _approvalService.CancelAsync(request, string.IsNullOrWhiteSpace(reason) ? S["Recalled by {0}.", actor ?? string.Empty] : reason, cancellationToken);
        }
        finally
        {
            Recalling = null;
        }
    }
}
