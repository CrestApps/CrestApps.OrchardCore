using System.Globalization;
using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Projects.Core;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.ChangeOrders;

/// <summary>
/// The <c>ChangeOrder</c> approval type: who sees a request is who sees its project; approving the last stage approves
/// the change order and adds its budget line, rejecting it rejects the change order. The decision's hooks run in the
/// decision's unit of work, so the change order moves after it is saved, in its own. A withdrawn request returns the change
/// order it asked about to draft in the same commit, so there is no moment in which it is submitted with nobody left to
/// decide it. Who wrote, submitted or last changed the figures of the change order never decides it, whatever the policy
/// allows.
/// </summary>
internal sealed class ChangeOrderApprovalTypeHandler : ApprovalTypeHandlerBase
{
    private readonly ChangeOrderStore _changeOrders;
    private readonly ICatalogManager<ChangeOrder> _manager;
    private readonly ProjectStore _projects;
    private readonly IProjectAccessService _access;

    internal readonly IStringLocalizer S;

    public ChangeOrderApprovalTypeHandler(
        ChangeOrderStore changeOrders,
        ICatalogManager<ChangeOrder> manager,
        ProjectStore projects,
        IProjectAccessService access,
        IStringLocalizer<ChangeOrderApprovalTypeHandler> stringLocalizer)
    {
        _changeOrders = changeOrders;
        _manager = manager;
        _projects = projects;
        _access = access;
        S = stringLocalizer;
    }

    public override async Task<bool> CanAccessAsync(ApprovalRequest request, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => request is not null
            && await _changeOrders.FindByIdAsync(request.SubjectId, cancellationToken) is { } changeOrder
            && await _projects.FindByIdAsync(changeOrder.ProjectId, cancellationToken) is { } project
            && await _access.CanViewAsync(user, project, cancellationToken);

    // A request made without a version, as the workflow Request approval task makes it, is about the submission as it is, so
    // it never replaces the one that waits, which would return the change order to draft.
    public override async Task<string> GetSubjectVersionAsync(ApprovalSubmission submission, CancellationToken cancellationToken = default)
        => await _changeOrders.FindByIdAsync(submission.SubjectId.Trim(), cancellationToken) is { } changeOrder
            ? VersionOf(changeOrder)
            : null;

    public override async Task DecidingAsync(ApprovalDecidingContext context, CancellationToken cancellationToken = default)
    {
        if (context.User?.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            && await _changeOrders.FindByIdAsync(context.Request.SubjectId, cancellationToken) is { } changeOrder
            && changeOrder.GetOwnUserIds().Contains(userId, StringComparer.Ordinal))
        {
            context.Refuse(S["You wrote, changed or submitted this change order, so someone else decides it."]);
        }
    }

    public override Task ApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => DecideLaterAsync(request, approve: true);

    public override Task RejectedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => DecideLaterAsync(request, approve: false);

    public override async Task CanceledAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
    {
        // Only the submission the request asked about goes back: a change order decided meanwhile, or withdrawn and
        // submitted again since, stays as it is.
        if (await _changeOrders.FindCommittedAsync(request.SubjectId, cancellationToken) is not { Status: ChangeOrderStatus.Submitted } changeOrder
            || (!string.IsNullOrEmpty(request.SubjectVersion) && !string.Equals(request.SubjectVersion, VersionOf(changeOrder), StringComparison.Ordinal)))
        {
            return;
        }

        changeOrder.ReturnToDraft();

        await _manager.UpdateAsync(changeOrder, null, cancellationToken);

        TellLater(changeOrder.ItemId);
    }

    /// <summary>
    /// The version of a change order its approval request is about: the moment it was submitted, to the second.
    /// </summary>
    /// <param name="changeOrder">The change order.</param>
    internal static string VersionOf(ChangeOrder changeOrder)
        => changeOrder.SubmittedUtc?.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);

    // The observers hear of the return to draft once it is saved.
    private static void TellLater(string changeOrderId)
        => ShellScope.AddDeferredTask(async scope =>
        {
            var services = scope.ServiceProvider;

            if (await services.GetRequiredService<ChangeOrderStore>().FindByIdAsync(changeOrderId) is not { Status: ChangeOrderStatus.Draft } changeOrder
                || await services.GetRequiredService<ProjectStore>().FindByIdAsync(changeOrder.ProjectId) is not { } project)
            {
                return;
            }

            foreach (var observer in services.GetServices<IProjectObserver>())
            {
                await observer.OnChangeOrderChangedAsync(project, changeOrder);
            }
        });

    private static Task DecideLaterAsync(ApprovalRequest request, bool approve)
    {
        var requestId = request.ItemId;
        var changeOrderId = request.SubjectId;
        var decision = request.Decisions.Count > 0 ? request.Decisions[^1] : null;
        var userId = decision?.UserId;
        var decidedBy = decision?.UserName;
        var note = decision?.Note;

        ShellScope.AddDeferredTask(async scope =>
        {
            var service = scope.ServiceProvider.GetRequiredService<IChangeOrderService>();
            var result = approve
                ? await service.ApproveAsync(changeOrderId, userId, decidedBy, note)
                : await service.RejectAsync(changeOrderId, userId, decidedBy, note);

            // The request is decided already, so a decision the change order refuses is only found again in the log.
            if (!result.Succeeded)
            {
                scope.ServiceProvider.GetRequiredService<ILogger<ChangeOrderApprovalTypeHandler>>()
                    .LogWarning("The change order {ChangeOrderId} wasn't {Decision}, as its approval request {RequestId} was: {Errors}", changeOrderId, approve ? "approved" : "rejected", requestId, string.Join(" ", result.Errors));
            }
        });

        return Task.CompletedTask;
    }
}

/// <summary>
/// Asks Approvals for a decision when a change order is submitted. Without a matching policy, someone with
/// <see cref="ProjectsPermissions.ApproveChangeOrders"/> decides it on the project's page, or the customer in the
/// portal. While a request waits, <see cref="ChangeOrderPendingApprovalCheck"/> lets nobody decide it elsewhere; should
/// one be decided at the moment its request is made, the request is withdrawn, so no approver is left deciding something
/// already decided.
/// </summary>
internal sealed class ChangeOrderApprovalRequestObserver : IProjectObserver
{
    private readonly IApprovalService _approvals;
    private readonly IApprovalRequestManager _requests;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger _logger;

    public ChangeOrderApprovalRequestObserver(IApprovalService approvals, IApprovalRequestManager requests, IHttpContextAccessor httpContextAccessor, ILogger<ChangeOrderApprovalRequestObserver> logger)
    {
        _approvals = approvals;
        _requests = requests;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public async Task OnChangeOrderChangedAsync(Project project, ChangeOrder changeOrder, CancellationToken cancellationToken = default)
    {
        if (changeOrder.Status is ChangeOrderStatus.Approved or ChangeOrderStatus.Applied or ChangeOrderStatus.Rejected)
        {
            await WithdrawAsync(changeOrder, cancellationToken);

            return;
        }

        if (changeOrder.Status != ChangeOrderStatus.Submitted)
        {
            return;
        }

        var result = await _approvals.RequestAsync(CreateSubmission(project, changeOrder, changeOrder.GetOwnUserIds()), _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal(), cancellationToken);

        if (!result.Succeeded && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("No approval request was made for the change order {ChangeOrderId}: {Errors}. Someone with the Approve change orders permission can decide it on the project's page.", changeOrder.ItemId, string.Join(" ", result.Errors));
        }
    }

    /// <summary>
    /// What Approvals is asked about a change order.
    /// </summary>
    /// <param name="project">Its project.</param>
    /// <param name="changeOrder">The change order.</param>
    /// <param name="ownUserIds">The people whose own figures these are, who aren't asked to decide them.</param>
    internal static ApprovalSubmission CreateSubmission(Project project, ChangeOrder changeOrder, IEnumerable<string> ownUserIds)
        => new()
        {
            SubjectKind = ProjectsConstants.ApprovalTypes.ChangeOrder,
            SubjectId = changeOrder.ItemId,
            SubjectUrl = $"~/Admin/projects/detail/{project.ItemId}?tab=changes",
            SubjectVersion = ChangeOrderApprovalTypeHandler.VersionOf(changeOrder),
            Title = $"{changeOrder.Number} {changeOrder.Title} ({project.Number} {project.Name})",
            Amount = changeOrder.AmountDelta,
            Currency = project.Currency,
            SubjectUserIds = [.. ownUserIds],
        };

    // A request the approvers decided is no longer pending, so only a change order decided elsewhere withdraws one. The
    // request is canceled by the system, not by the person who decided the change order.
    private async Task WithdrawAsync(ChangeOrder changeOrder, CancellationToken cancellationToken)
    {
        if (await _requests.FindPendingAsync(ProjectsConstants.ApprovalTypes.ChangeOrder, changeOrder.ItemId, cancellationToken: cancellationToken) is not { } pending)
        {
            return;
        }

        var decision = changeOrder.Status == ChangeOrderStatus.Rejected ? "rejected" : "approved";
        var reason = string.IsNullOrWhiteSpace(changeOrder.DecidedBy)
            ? $"The change order was {decision} outside this request."
            : $"The change order was {decision} by {changeOrder.DecidedBy} outside this request.";

        if (!await _approvals.CancelAsync(pending, reason, cancellationToken) && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("The approval request {RequestId} of the change order {ChangeOrderId} wasn't withdrawn: it was decided or changed at the same time.", pending.ItemId, changeOrder.ItemId);
        }
    }
}

/// <summary>
/// Keeps a change order that waits in Approvals from being decided anywhere else (the project's page, the customer's
/// portal or a workflow): that would skip the stages left. The approvers' own decision closes the request first.
/// </summary>
internal sealed class ChangeOrderPendingApprovalCheck : IChangeOrderDecisionCheck
{
    private readonly IApprovalRequestManager _requests;

    internal readonly IStringLocalizer S;

    public ChangeOrderPendingApprovalCheck(IApprovalRequestManager requests, IStringLocalizer<ChangeOrderPendingApprovalCheck> stringLocalizer)
    {
        _requests = requests;
        S = stringLocalizer;
    }

    public async Task<string> GetBlockerAsync(ChangeOrder changeOrder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changeOrder);

        return await _requests.FindPendingAsync(ProjectsConstants.ApprovalTypes.ChangeOrder, changeOrder.ItemId, cancellationToken: cancellationToken) is null
            ? null
            : S["The change order is waiting in Approvals. Decide it on its approval request."];
    }
}

/// <summary>
/// Keeps a change order a draft while its approval policy names nobody who may decide it: the people whose own figures it
/// holds never do, so its request would wait for good. Without a policy, the project's page decides and nothing is held.
/// </summary>
internal sealed class ChangeOrderApproversCheck : IChangeOrderSubmitCheck
{
    private readonly IApprovalPolicySimulator _simulator;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    public ChangeOrderApproversCheck(IApprovalPolicySimulator simulator, IHttpContextAccessor httpContextAccessor, IStringLocalizer<ChangeOrderApproversCheck> stringLocalizer)
    {
        _simulator = simulator;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    public async Task<string> GetBlockerAsync(Project project, ChangeOrder changeOrder, ClaimsPrincipal requester, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(changeOrder);

        // The request is made for the person signed in (see ChangeOrderApprovalRequestObserver), also when a workflow submits.
        var person = requester ?? _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal();
        var authors = changeOrder.GetOwnUserIds();
        IReadOnlyList<string> own = requester?.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } submitterId ? [.. authors, submitterId] : authors;
        var simulation = await SimulateAsync(own, person);

        if (simulation.Policy is null || HasApprovers(simulation, own))
        {
            return null;
        }

        var policy = simulation.Policy.Title ?? simulation.Policy.Name;

        // Someone else may submit it when only the person who submits it now is missing among the approvers.
        return HasApprovers(await SimulateAsync(authors, new ClaimsPrincipal()), authors)
            ? S["Under the approval policy '{0}' nobody but you can approve this change order, so someone else has to submit it.", policy]
            : S["Nobody but its author, or whoever changed it, can approve this change order under the approval policy '{0}'. It stays a draft until the policy has another approver.", policy];

        Task<ApprovalSimulation> SimulateAsync(IEnumerable<string> ownUserIds, ClaimsPrincipal asker)
            => _simulator.SimulateAsync(ChangeOrderApprovalRequestObserver.CreateSubmission(project, changeOrder, ownUserIds), asker, cancellationToken);
    }

    // A policy may let the people a request is about decide it; a change order's never may.
    private static bool HasApprovers(ApprovalSimulation simulation, IReadOnlyList<string> ownUserIds)
        => simulation.Stages.All(stage => stage.Approvers.Any(approver => !ownUserIds.Contains(approver.UserId, StringComparer.Ordinal)));
}

/// <summary>
/// Registers the <c>ChangeOrder</c> approval type when Approvals is on.
/// </summary>
[RequireFeatures(ApprovalsConstants.Features.Approvals)]
public sealed class ApprovalsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddApprovalType<ChangeOrderApprovalTypeHandler>(ProjectsConstants.ApprovalTypes.ChangeOrder, type =>
        {
            type.DisplayName = LocalizationSource.Create<ChangeOrderApprovalTypeHandler>("Change order");
            type.Description = LocalizationSource.Create<ChangeOrderApprovalTypeHandler>("A change of a project's scope, effort and budget, approved before it is added to the budget.");
            type.Conditions = ApprovalConditions.Amount;
            // The type moves money, so an e-mailed decision link asks the approver to sign in: a forwarded e-mail is not enough.
            type.RequireSignedInDecision = true;
        });
        services.AddProjectObserver<ChangeOrderApprovalRequestObserver>();
        services.AddChangeOrderDecisionCheck<ChangeOrderPendingApprovalCheck>();
        services.AddChangeOrderSubmitCheck<ChangeOrderApproversCheck>();
    }
}
