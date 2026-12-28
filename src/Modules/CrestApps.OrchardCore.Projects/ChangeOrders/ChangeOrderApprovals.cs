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
/// decide it. Who wrote the change order never decides it, whatever the policy allows.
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

    public override async Task DecidingAsync(ApprovalDecidingContext context, CancellationToken cancellationToken = default)
    {
        if (context.User?.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            && await _changeOrders.FindByIdAsync(context.Request.SubjectId, cancellationToken) is { } changeOrder
            && string.Equals(changeOrder.OwnerId, userId, StringComparison.Ordinal))
        {
            context.Refuse(S["You wrote this change order, so someone else decides it."]);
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
        var changeOrderId = request.SubjectId;
        var decision = request.Decisions.Count > 0 ? request.Decisions[^1] : null;
        var decidedBy = decision?.UserName;
        var note = decision?.Note;

        ShellScope.AddDeferredTask(async scope =>
        {
            var service = scope.ServiceProvider.GetRequiredService<IChangeOrderService>();

            if (approve)
            {
                await service.ApproveAsync(changeOrderId, decidedBy, note);
            }
            else
            {
                await service.RejectAsync(changeOrderId, decidedBy, note);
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

        var result = await _approvals.RequestAsync(new ApprovalSubmission
        {
            SubjectKind = ProjectsConstants.ApprovalTypes.ChangeOrder,
            SubjectId = changeOrder.ItemId,
            SubjectUrl = $"~/Admin/projects/detail/{project.ItemId}?tab=changes",
            SubjectVersion = ChangeOrderApprovalTypeHandler.VersionOf(changeOrder),
            Title = $"{changeOrder.Number} {changeOrder.Title} ({project.Number} {project.Name})",
            Amount = changeOrder.AmountDelta,
            Currency = project.Currency,
            // Who wrote it isn't asked to decide it.
            SubjectUserIds = string.IsNullOrEmpty(changeOrder.OwnerId) ? [] : [changeOrder.OwnerId],
        }, _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal(), cancellationToken);

        if (!result.Succeeded && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("No approval request was made for the change order {ChangeOrderId}: {Errors}. Someone with the Approve change orders permission can decide it on the project's page.", changeOrder.ItemId, string.Join(" ", result.Errors));
        }
    }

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
    }
}
