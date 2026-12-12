using System.Security.Claims;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.ChangeOrders;

/// <summary>
/// The <c>ChangeOrder</c> approval type: who sees a request is who sees its project; approving the last stage approves
/// the change order and adds its budget line, rejecting it rejects the change order. The decision's hooks run in the
/// decision's unit of work, so the change order moves after it is saved, in its own.
/// </summary>
internal sealed class ChangeOrderApprovalTypeHandler : ApprovalTypeHandlerBase
{
    private readonly ChangeOrderStore _changeOrders;
    private readonly ProjectStore _projects;
    private readonly IProjectAccessService _access;

    public ChangeOrderApprovalTypeHandler(ChangeOrderStore changeOrders, ProjectStore projects, IProjectAccessService access)
    {
        _changeOrders = changeOrders;
        _projects = projects;
        _access = access;
    }

    public override async Task<bool> CanAccessAsync(ApprovalRequest request, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => request is not null
            && await _changeOrders.FindByIdAsync(request.SubjectId, cancellationToken) is { } changeOrder
            && await _projects.FindByIdAsync(changeOrder.ProjectId, cancellationToken) is { } project
            && await _access.CanViewAsync(user, project, cancellationToken);

    public override Task ApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => DecideLaterAsync(request, approve: true);

    public override Task RejectedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => DecideLaterAsync(request, approve: false);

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
/// <see cref="ProjectsPermissions.ApproveChangeOrders"/> decides it on the project's page.
/// </summary>
internal sealed class ChangeOrderApprovalRequestObserver : IProjectObserver
{
    private readonly IApprovalService _approvals;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger _logger;

    public ChangeOrderApprovalRequestObserver(IApprovalService approvals, IHttpContextAccessor httpContextAccessor, ILogger<ChangeOrderApprovalRequestObserver> logger)
    {
        _approvals = approvals;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public async Task OnChangeOrderChangedAsync(Project project, ChangeOrder changeOrder, CancellationToken cancellationToken = default)
    {
        if (changeOrder.Status != ChangeOrderStatus.Submitted)
        {
            return;
        }

        var result = await _approvals.RequestAsync(new ApprovalSubmission
        {
            SubjectKind = ProjectsConstants.ApprovalTypes.ChangeOrder,
            SubjectId = changeOrder.ItemId,
            SubjectUrl = $"~/Admin/projects/detail/{project.ItemId}?tab=changes",
            Title = $"{changeOrder.Number} {changeOrder.Title} ({project.Number} {project.Name})",
            Amount = changeOrder.AmountDelta,
            Currency = project.Currency,
        }, _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal(), cancellationToken);

        if (!result.Succeeded && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("No approval request was made for the change order {ChangeOrderId}: {Errors}. Someone with the Approve change orders permission can decide it on the project's page.", changeOrder.ItemId, string.Join(" ", result.Errors));
        }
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
        });
        services.AddProjectObserver<ChangeOrderApprovalRequestObserver>();
    }
}
