using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// Describes the Approvals workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<ApprovalRequestedEventSchema>()
            .AddWorkflowActivitySchema<ApprovalApprovedEventSchema>()
            .AddWorkflowActivitySchema<ApprovalRejectedEventSchema>()
            .AddWorkflowActivitySchema<ApprovalPartlyApprovedEventSchema>()
            .AddWorkflowActivitySchema<ApprovalStageApprovedEventSchema>()
            .AddWorkflowActivitySchema<ApprovalCanceledEventSchema>()
            .AddWorkflowActivitySchema<RequestApprovalTaskSchema>()
            .AddWorkflowActivitySchema<ApproveRequestTaskSchema>()
            .AddWorkflowActivitySchema<RejectRequestTaskSchema>()
            .AddWorkflowActivitySchema<GetApprovalRequestTaskSchema>()
            .AddWorkflowActivitySchema<ApprovalDelegationCreatedEventSchema>()
            .AddWorkflowActivitySchema<ApprovalDelegationRemovedEventSchema>()
            .AddWorkflowActivitySchema<DelegateApprovalsTaskSchema>();
    }
}
