using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// The <c>TimeApproval</c> approval type: the people the approver sources name (the project manager of a project task
/// in the period, from Projects) decide every stage beside the policy's approvers (the person's manager); the period
/// follows the request when it is approved, rejected or withdrawn.
/// </summary>
public sealed class TimeApprovalTypeHandler : ApprovalTypeHandlerBase
{
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalTypeHandler"/> class.
    /// </summary>
    /// <param name="services">The services, to reach the time approvals when a request or a decision comes.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TimeApprovalTypeHandler(IServiceProvider services, IStringLocalizer<TimeApprovalTypeHandler> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task RequestingAsync(ApprovalRequestingContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var submission = _services.GetRequiredService<TimeApprovalSubmission>();

        if (submission.Approval is null || !string.Equals(submission.Approval.ItemId, context.Request.SubjectId, StringComparison.Ordinal))
        {
            context.Refuse(S["Submit time from 'My week' or the time approval's page."]);

            return;
        }

        foreach (var source in _services.GetServices<ITimeApprovalApproverSource>())
        {
            var userIds = await source.GetApproverUserIdsAsync(submission.Approval, submission.Entries, cancellationToken);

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

        if (await _services.GetRequiredService<ITimeApprovalService>().FindByIdAsync(request.SubjectId, cancellationToken) is not { } approval)
        {
            return false;
        }

        var access = _services.GetRequiredService<ITimeApprovalAccessService>();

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
        if (_services.GetService<IApprovalDelegationService>() is not { } delegations)
        {
            return false;
        }

        foreach (var delegation in await delegations.ListForDelegateAsync(userId, request.SubjectKind, cancellationToken))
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
        => _services.GetRequiredService<ITimeApprovalService>() is TimeApprovalService service
            ? service.RequestClosedAsync(request, cancellationToken)
            : Task.CompletedTask;
}

/// <summary>
/// Adds the approval policy time approvals are submitted under when there is none: the person's manager approves.
/// </summary>
public sealed class TimeApprovalPolicySeeder
{
    private readonly INamedCatalogManager<ApprovalPolicy> _policies;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalPolicySeeder"/> class.
    /// </summary>
    /// <param name="policies">The approval policies.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TimeApprovalPolicySeeder(INamedCatalogManager<ApprovalPolicy> policies, IStringLocalizer<TimeApprovalPolicySeeder> stringLocalizer)
    {
        _policies = policies;
        S = stringLocalizer;
    }

    /// <summary>
    /// Adds the policy when it is missing.
    /// </summary>
    /// <returns>A task.</returns>
    public async Task SeedAsync()
    {
        if (await _policies.FindByNameAsync(TimeTrackerConstants.ApprovalPolicyName) is not null)
        {
            return;
        }

        var policy = await _policies.NewAsync();

        policy.Name = TimeTrackerConstants.ApprovalPolicyName;
        policy.Title = S["Time approval"];
        policy.Description = S["A person's time for a period is approved before it is billed or paid. Their manager decides; Projects adds the project managers of the period's project tasks."];
        policy.Type = TimeTrackerConstants.ApprovalSubjectKind;
        policy.Stages =
        [
            new ApprovalStage
            {
                Title = S["Manager"],
                RequiredApprovals = 1,
                Approvers =
                [
                    new ApproverRule { Kind = ApproverRuleKinds.Manager },
                    new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = TimeTrackerPermissions.ApproveTime.Name },
                ],
            },
        ];
        policy.RequiredApprovals = 1;
        policy.DueAfterHours = 72;
        await _policies.CreateAsync(policy);
    }
}
