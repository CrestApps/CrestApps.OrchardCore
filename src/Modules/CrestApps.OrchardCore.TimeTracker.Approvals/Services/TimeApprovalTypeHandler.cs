using System.Security.Claims;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// The <c>TimeApproval</c> approval type: the people the approver sources name (the project manager of a project task
/// in the period, from Projects) decide every stage beside the policy's approvers (the person's manager); the period
/// follows the request when it is approved, rejected or withdrawn.
/// </summary>
public sealed class TimeApprovalTypeHandler : ApprovalTypeHandlerBase
{
    private readonly TimeApprovalSubmission _submission;
    private readonly Lazy<ITimeApprovalService> _approvals;
    private readonly Lazy<ITimeApprovalAccessService> _access;
    private readonly Lazy<IEnumerable<ITimeApprovalApproverSource>> _approverSources;
    private readonly IApprovalDelegationService _delegations;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalTypeHandler"/> class.
    /// </summary>
    /// <param name="submission">The time approval submission.</param>
    /// <param name="approvals">The time approval service, resolved when used.</param>
    /// <param name="access">The time approval access service, resolved when used.</param>
    /// <param name="approverSources">The time approval approver sources, resolved when used.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="delegations">The approval delegation service, or <see langword="null"/> when its feature is off.</param>
    public TimeApprovalTypeHandler(
        TimeApprovalSubmission submission,
        Lazy<ITimeApprovalService> approvals,
        Lazy<ITimeApprovalAccessService> access,
        Lazy<IEnumerable<ITimeApprovalApproverSource>> approverSources,
        IStringLocalizer<TimeApprovalTypeHandler> stringLocalizer,
        IApprovalDelegationService delegations = null)
    {
        _submission = submission;
        _approvals = approvals;
        _access = access;
        _approverSources = approverSources;
        _delegations = delegations;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task RequestingAsync(ApprovalRequestingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (_submission.Approval is null || !string.Equals(_submission.Approval.ItemId, context.Request.SubjectId, StringComparison.Ordinal))
        {
            context.Refuse(S["Submit time from 'My week' or the time approval's page."]);

            return;
        }

        foreach (var source in _approverSources.Value)
        {
            var userIds = await source.GetApproverUserIdsAsync(_submission.Approval, _submission.Entries, cancellationToken);

            if (userIds is { Count: > 0 })
            {
                context.AddApprover(new ApproverRule { Kind = ApproverRuleKinds.Users, Value = string.Join(',', userIds.Distinct(StringComparer.Ordinal)) });
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// People a permission rule names decide only the time of the people they manage, or anyone's when they may see
    /// everyone's time. The people the approver sources named on the request (such as the project manager of a project
    /// task in the period) decide it too, and so does the delegate of a manager or of such a person.
    /// </remarks>
    public override async Task<bool> CanAccessAsync(ApprovalRequest request, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await _approvals.Value.FindByIdAsync(request.SubjectId, cancellationToken) is not { } approval)
        {
            return false;
        }

        var access = _access.Value;

        if (await access.CanManageAsync(user, approval, cancellationToken))
        {
            return true;
        }

        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return false;
        }

        var named = NamedUserIds(request);

        if (named.Contains(userId))
        {
            return true;
        }

        // A delegate decides for the approver who handed their approvals over: one named on the request, or the
        // person's manager.
        if (_delegations is null)
        {
            return false;
        }

        foreach (var delegation in await _delegations.ListForDelegateAsync(userId, request.SubjectKind, cancellationToken))
        {
            if (string.IsNullOrEmpty(delegation.DelegatorUserId))
            {
                continue;
            }

            if (named.Contains(delegation.DelegatorUserId)
                || (access is TimeApprovalAccessService service && await service.ManagesAsync(delegation.DelegatorUserId, approval, cancellationToken)))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override Task ApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => ClosedAsync(request, cancellationToken);

    /// <inheritdoc/>
    public override Task RejectedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => ClosedAsync(request, cancellationToken);

    /// <inheritdoc/>
    public override Task CanceledAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => ClosedAsync(request, cancellationToken);

    /// <inheritdoc/>
    public override Task<string> GetSubjectUrlAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(string.IsNullOrEmpty(request?.SubjectId) ? null : "~/Admin/time/approvals/" + request.SubjectId);

    // The people a Users rule of the request's current stage names, such as those the approver sources added.
    private static HashSet<string> NamedUserIds(ApprovalRequest request)
    {
        var rules = request.Stages is { Count: > 0 } || request.Approvers is { Count: > 0 } ? request.GetCurrentStage()?.Approvers ?? [] : [];

        return rules
            .Where(rule => string.Equals(rule.Kind, ApproverRuleKinds.Users, StringComparison.Ordinal) && !string.IsNullOrEmpty(rule.Value))
            .SelectMany(rule => rule.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToHashSet(StringComparer.Ordinal);
    }

    private Task ClosedAsync(ApprovalRequest request, CancellationToken cancellationToken)
        => _approvals.Value is TimeApprovalService service
            ? service.RequestClosedAsync(request, cancellationToken)
            : Task.CompletedTask;
}
