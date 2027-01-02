using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Projects.Workflows;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Describes the Projects workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<ProjectCreatedEventSchema>()
            .AddWorkflowActivitySchema<ProjectUpdatedEventSchema>()
            .AddWorkflowActivitySchema<ProjectDeletedEventSchema>()
            .AddWorkflowActivitySchema<ProjectStatusChangedEventSchema>()
            .AddWorkflowActivitySchema<ProjectClosedEventSchema>()
            .AddWorkflowActivitySchema<ProjectTaskCreatedEventSchema>()
            .AddWorkflowActivitySchema<ProjectTaskUpdatedEventSchema>()
            .AddWorkflowActivitySchema<ProjectTaskDeletedEventSchema>()
            .AddWorkflowActivitySchema<ProjectTaskStatusChangedEventSchema>()
            .AddWorkflowActivitySchema<ProjectTaskRescheduledEventSchema>()
            .AddWorkflowActivitySchema<MilestoneAchievedEventSchema>()
            .AddWorkflowActivitySchema<ProjectTypeChangedEventSchema>()
            .AddWorkflowActivitySchema<ChangeProjectStatusTaskSchema>()
            .AddWorkflowActivitySchema<RecalculateProjectScheduleTaskSchema>()
            .AddWorkflowActivitySchema<AddProjectTaskTaskSchema>()
            .AddWorkflowActivitySchema<SetProjectTaskStatusTaskSchema>()
            .AddWorkflowActivitySchema<AchieveMilestoneTaskSchema>()
            .AddWorkflowActivitySchema<SetProjectTypeActiveTaskSchema>()
            .AddWorkflowActivitySchema<BudgetThresholdReachedEventSchema>()
            .AddWorkflowActivitySchema<BaselineCapturedEventSchema>()
            .AddWorkflowActivitySchema<ChangeOrderChangedEventSchema>()
            .AddWorkflowActivitySchema<ChangeOrderApprovedEventSchema>()
            .AddWorkflowActivitySchema<CaptureBaselineTaskSchema>()
            .AddWorkflowActivitySchema<SubmitChangeOrderTaskSchema>()
            .AddWorkflowActivitySchema<DecideChangeOrderTaskSchema>();
    }
}
