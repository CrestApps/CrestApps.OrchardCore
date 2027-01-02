using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Workflows;
using CrestApps.OrchardCore.Rates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Starts workflows when projects, tasks and types change, and changes them from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<ProjectCreatedEvent, ProjectsEventDisplayDriver<ProjectCreatedEvent>>();
        services.AddActivity<ProjectUpdatedEvent, ProjectsEventDisplayDriver<ProjectUpdatedEvent>>();
        services.AddActivity<ProjectDeletedEvent, ProjectsEventDisplayDriver<ProjectDeletedEvent>>();
        services.AddActivity<ProjectStatusChangedEvent, ProjectsEventDisplayDriver<ProjectStatusChangedEvent>>();
        services.AddActivity<ProjectClosedEvent, ProjectsEventDisplayDriver<ProjectClosedEvent>>();
        services.AddActivity<ProjectTaskCreatedEvent, ProjectsEventDisplayDriver<ProjectTaskCreatedEvent>>();
        services.AddActivity<ProjectTaskUpdatedEvent, ProjectsEventDisplayDriver<ProjectTaskUpdatedEvent>>();
        services.AddActivity<ProjectTaskDeletedEvent, ProjectsEventDisplayDriver<ProjectTaskDeletedEvent>>();
        services.AddActivity<ProjectTaskStatusChangedEvent, ProjectsEventDisplayDriver<ProjectTaskStatusChangedEvent>>();
        services.AddActivity<ProjectTaskRescheduledEvent, ProjectsEventDisplayDriver<ProjectTaskRescheduledEvent>>();
        services.AddActivity<MilestoneAchievedEvent, ProjectsEventDisplayDriver<MilestoneAchievedEvent>>();
        services.AddActivity<ProjectTypeChangedEvent, ProjectsEventDisplayDriver<ProjectTypeChangedEvent>>();
        services.AddActivity<ChangeProjectStatusTask, ProjectsTaskDisplayDriver<ChangeProjectStatusTask>>();
        services.AddActivity<RecalculateProjectScheduleTask, ProjectsTaskDisplayDriver<RecalculateProjectScheduleTask>>();
        services.AddActivity<AddProjectTaskTask, ProjectsTaskDisplayDriver<AddProjectTaskTask>>();
        services.AddActivity<SetProjectTaskStatusTask, ProjectsTaskDisplayDriver<SetProjectTaskStatusTask>>();
        services.AddActivity<AchieveMilestoneTask, ProjectsTaskDisplayDriver<AchieveMilestoneTask>>();
        services.AddActivity<SetProjectTypeActiveTask, ProjectsTaskDisplayDriver<SetProjectTypeActiveTask>>();
        services.AddActivity<BudgetThresholdReachedEvent, ProjectsEventDisplayDriver<BudgetThresholdReachedEvent>>();
        services.AddActivity<BaselineCapturedEvent, ProjectsEventDisplayDriver<BaselineCapturedEvent>>();
        services.AddActivity<ChangeOrderChangedEvent, ProjectsEventDisplayDriver<ChangeOrderChangedEvent>>();
        services.AddActivity<ChangeOrderApprovedEvent, ProjectsEventDisplayDriver<ChangeOrderApprovedEvent>>();
        services.AddActivity<CaptureBaselineTask, ProjectsTaskDisplayDriver<CaptureBaselineTask>>();
        services.AddActivity<SubmitChangeOrderTask, ProjectsTaskDisplayDriver<SubmitChangeOrderTask>>();
        services.AddActivity<DecideChangeOrderTask, ProjectsTaskDisplayDriver<DecideChangeOrderTask>>();
        services.AddProjectObserver<ProjectBudgetWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ChangeOrder>, ChangeOrderWorkflowHandler>());
        services.AddProjectObserver<ProjectWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Project>, ProjectWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ProjectTask>, ProjectTaskWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ProjectType>, ProjectTypeWorkflowHandler>());
    }
}
