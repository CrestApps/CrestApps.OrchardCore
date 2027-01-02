using Microsoft.Extensions.DependencyInjection.Extensions;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// Starts workflows when approvals are asked for and decided, and asks, approves and rejects from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<ApprovalRequestedEvent, ApprovalEventActivityDisplayDriver<ApprovalRequestedEvent>>();
        services.AddActivity<ApprovalApprovedEvent, ApprovalEventActivityDisplayDriver<ApprovalApprovedEvent>>();
        services.AddActivity<ApprovalRejectedEvent, ApprovalEventActivityDisplayDriver<ApprovalRejectedEvent>>();
        services.AddActivity<ApprovalPartlyApprovedEvent, ApprovalEventActivityDisplayDriver<ApprovalPartlyApprovedEvent>>();
        services.AddActivity<ApprovalStageApprovedEvent, ApprovalEventActivityDisplayDriver<ApprovalStageApprovedEvent>>();
        services.AddActivity<ApprovalCanceledEvent, ApprovalEventActivityDisplayDriver<ApprovalCanceledEvent>>();
        services.AddActivity<RequestApprovalTask, ApprovalTaskDisplayDriver<RequestApprovalTask>>();
        services.AddActivity<ApproveRequestTask, ApprovalTaskDisplayDriver<ApproveRequestTask>>();
        services.AddActivity<RejectRequestTask, ApprovalTaskDisplayDriver<RejectRequestTask>>();
        services.AddActivity<GetApprovalRequestTask, ApprovalTaskDisplayDriver<GetApprovalRequestTask>>();
        services.AddApprovalObserver<ApprovalsWorkflowObserver>();
        services.AddActivity<ApprovalDelegationCreatedEvent, ApprovalDelegationEventDisplayDriver<ApprovalDelegationCreatedEvent>>();
        services.AddActivity<ApprovalDelegationRemovedEvent, ApprovalDelegationEventDisplayDriver<ApprovalDelegationRemovedEvent>>();
        services.AddActivity<DelegateApprovalsTask, DelegateApprovalsTaskDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ApprovalDelegation>, ApprovalDelegationWorkflowHandler>());
    }
}
