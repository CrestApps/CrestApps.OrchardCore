using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.ChangeOrders;

/// <summary>
/// Withdraws the approval requests of the change orders a closed or cancelled project returned to draft, so no approver is
/// left deciding something that can't be applied any more.
/// </summary>
internal sealed class EndedProjectApprovalObserver : IProjectObserver
{
    private readonly IApprovalService _approvals;
    private readonly IApprovalRequestManager _requests;
    private readonly ILogger _logger;

    public EndedProjectApprovalObserver(IApprovalService approvals, IApprovalRequestManager requests, ILogger<EndedProjectApprovalObserver> logger)
    {
        _approvals = approvals;
        _requests = requests;
        _logger = logger;
    }

    public async Task OnChangeOrderChangedAsync(Project project, ChangeOrder changeOrder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(changeOrder);

        if (changeOrder.Status != ChangeOrderStatus.Draft
            || ProjectLifecycle.IsOpen(project.Status)
            || await _requests.FindPendingAsync(ProjectsConstants.ApprovalTypes.ChangeOrder, changeOrder.ItemId, cancellationToken: cancellationToken) is not { } pending)
        {
            return;
        }

        var reason = project.Status == ProjectStatus.Cancelled ? "The project was cancelled." : "The project was closed.";

        if (!await _approvals.CancelAsync(pending, reason, cancellationToken) && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("The approval request {RequestId} of the change order {ChangeOrderId} wasn't withdrawn: it was decided or changed at the same time.", pending.ItemId, changeOrder.ItemId);
        }
    }
}

/// <summary>
/// Withdraws the change orders' approval requests when their project ends, with Approvals on.
/// </summary>
[RequireFeatures(ApprovalsConstants.Features.Approvals)]
public sealed class EndedProjectApprovalsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddProjectObserver<EndedProjectApprovalObserver>();
}
