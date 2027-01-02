using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Approvals;

/// <summary>
/// Describes the time approval workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<TimeApprovalChangedEventSchema>()
            .AddWorkflowActivitySchema<TimeApprovalSubmittedEventSchema>()
            .AddWorkflowActivitySchema<TimeApprovalApprovedEventSchema>()
            .AddWorkflowActivitySchema<TimeApprovalRejectedEventSchema>()
            .AddWorkflowActivitySchema<TimeApprovalRecalledEventSchema>()
            .AddWorkflowActivitySchema<TimeApprovalPostedEventSchema>()
            .AddWorkflowActivitySchema<TimeEntryPostedEventSchema>()
            .AddWorkflowActivitySchema<SubmitTimeApprovalTaskSchema>()
            .AddWorkflowActivitySchema<RecallTimeApprovalTaskSchema>()
            .AddWorkflowActivitySchema<PostTimeApprovalTaskSchema>();
    }
}
