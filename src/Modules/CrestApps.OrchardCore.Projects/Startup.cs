using CrestApps.Core.Services;
using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Deployments;
using CrestApps.OrchardCore.Projects.Drivers;
using CrestApps.OrchardCore.Projects.Migrations;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Navigation;
using CrestApps.OrchardCore.Projects.Recipes;
using CrestApps.OrchardCore.Projects.Reports;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.Workflows;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Registers projects, their tasks and types, their pages, the scheduler and the extension points other modules use.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ProjectsConstants.CollectionName));
        services.AddProjectsCore();
        services.AddPermissionProvider<ProjectsPermissionsProvider>();
        services.AddIndexProvider<ProjectIndexProvider>();
        services.AddIndexProvider<ProjectMemberIndexProvider>();
        services.AddIndexProvider<ProjectTaskIndexProvider>();
        services.AddIndexProvider<ProjectTypeIndexProvider>();
        services.AddIndexProvider<ProjectTemplateIndexProvider>();
        services.AddIndexProvider<ChangeOrderIndexProvider>();
        services.AddDataMigration<ProjectsMigrations>();
        services.AddDisplayDriver<Project, ProjectDisplayDriver>();
        services.AddDisplayDriver<ProjectTask, ProjectTaskDisplayDriver>();
        services.AddDisplayDriver<ProjectType, ProjectTypeDisplayDriver>();
        services.AddNavigationProvider<ProjectsAdminMenu>();
        services.AddRecordSource<ProjectRecordSource>();
        services.AddRecordSource<ProjectTaskRecordSource>();
        services.AddTimelineAccessProvider<ProjectTimelineAccess>();
        services.AddRateScope<ProjectRateScopeProvider>(RatesConstants.ScopeKinds.Project, LocalizationSource.Create<Startup>("Project"));
    }
}

/// <summary>
/// Lets files be attached to projects when Attachments is on.
/// </summary>
[RequireFeatures(AttachmentsConstants.Features.Attachments)]
public sealed class AttachmentsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAttachmentAccessProvider<ProjectAttachmentAccess>();
    }
}

/// <summary>
/// Imports projects, tasks and types with recipe steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<ProjectTypesRecipeStep>();
        services.AddRecipeExecutionStep<ProjectsRecipeStep>();
        services.AddRecipeExecutionStep<ProjectTasksRecipeStep>();
    }
}

/// <summary>
/// Exports projects, tasks and types with deployment steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<ProjectTypesDeploymentSource, ProjectTypesDeploymentStep, SummaryDeploymentStepDisplayDriver<ProjectTypesDeploymentStep>>();
        services.AddDeployment<ProjectsDeploymentSource, ProjectsDeploymentStep, SummaryDeploymentStepDisplayDriver<ProjectsDeploymentStep>>();
        services.AddDeployment<ProjectTasksDeploymentSource, ProjectTasksDeploymentStep, SummaryDeploymentStepDisplayDriver<ProjectTasksDeploymentStep>>();
    }
}

/// <summary>
/// Describes the Projects recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ProjectTypesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, ProjectsRecipeStepSchema>();
        services.AddScoped<IRecipeStep, ProjectTasksRecipeStepSchema>();
        services.AddDeploymentStepSchema<ProjectTypesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ProjectsDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ProjectTasksDeploymentStepSchema>();
    }
}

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
        services.AddProjectObserver<ProjectWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Project>, ProjectWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ProjectTask>, ProjectTaskWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ProjectType>, ProjectTypeWorkflowHandler>());
    }
}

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
            .AddWorkflowActivitySchema<SetProjectTypeActiveTaskSchema>();
    }
}

/// <summary>
/// Exposes projects and their tasks as the Projects data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<ProjectsReportDataSource>()
            .AddScoped<IProjectsReportDataSet, ProjectsDataSet>()
            .AddScoped<IProjectsReportDataSet, ProjectTasksDataSet>();
    }
}

/// <summary>
/// Provides the Projects permissions.
/// </summary>
internal sealed class ProjectsPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        ProjectsPermissions.ManageProjects,
        ProjectsPermissions.ViewAllProjects,
        ProjectsPermissions.ViewOwnProjects,
        ProjectsPermissions.ManageProjectTemplates,
        ProjectsPermissions.ApproveChangeOrders,
        ProjectsPermissions.ViewProjectFinancials,
    ];

    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = _allPermissions,
            },
        ];
}
