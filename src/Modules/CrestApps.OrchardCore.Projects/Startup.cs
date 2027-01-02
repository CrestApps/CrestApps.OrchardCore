using CrestApps.Core.Services;
using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Deployments;
using CrestApps.OrchardCore.Projects.Drivers;
using CrestApps.OrchardCore.Projects.Migrations;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Navigation;
using CrestApps.OrchardCore.Projects.Recipes;
using CrestApps.OrchardCore.Projects.Reports;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.Templates;
using CrestApps.OrchardCore.Projects.Workflows;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Users;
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
        services.AddInvariantNumberInputs();
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ProjectsConstants.CollectionName));
        services.AddProjectsCore();
        services.AddPermissionProvider<ProjectsPermissionsProvider>();
        services.AddIndexProvider<ProjectIndexProvider>();
        services.AddIndexProvider<ProjectMemberIndexProvider>();
        services.AddScoped<IAccessReviewSource, ProjectAccessReviewSource>();
        services.AddPersonalDataContributor<ProjectPersonalDataContributor>();
        services.AddIndexProvider<ProjectTaskIndexProvider>();
        services.AddIndexProvider<ProjectTypeIndexProvider>();
        services.AddIndexProvider<ProjectTemplateIndexProvider>();
        services.AddIndexProvider<ChangeOrderIndexProvider>();
        services.AddDataMigration<ProjectsMigrations>();
        services.AddScoped<ProjectReferenceCheck>();
        services.AddScoped<ProjectTimeAccess>();
        services.AddDisplayDriver<Project, ProjectDisplayDriver>();
        services.AddDisplayDriver<ProjectTask, ProjectTaskDisplayDriver>();
        services.AddDisplayDriver<ProjectType, ProjectTypeDisplayDriver>();
        services.AddDisplayDriver<ChangeOrder, ChangeOrderDisplayDriver>();
        services.AddNavigationProvider<ProjectsAdminMenu>();
        services.AddRecordSource<ProjectRecordSource>();
        services.AddRecordSource<ProjectTaskRecordSource>();
        services.AddTimelineAccessProvider<ProjectTimelineAccess>();
        services.AddRateScope<ProjectRateScopeProvider>(RatesConstants.ScopeKinds.Project, LocalizationSource.Create<Startup>("Project"), CrestApps.OrchardCore.Rates.Services.RateScopeOrders.Project);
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
        services.AddRecipeExecutionStep<ChangeOrdersRecipeStep>();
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
        services.AddDeployment<ChangeOrdersDeploymentSource, ChangeOrdersDeploymentStep, SummaryDeploymentStepDisplayDriver<ChangeOrdersDeploymentStep>>();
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
        services.AddScoped<IRecipeStep, ChangeOrdersRecipeStepSchema>();
        services.AddDeploymentStepSchema<ProjectTypesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ProjectsDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ProjectTasksDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ChangeOrdersDeploymentStepSchema>();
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
            .AddScoped<IProjectsReportDataSet, ProjectTasksDataSet>()
            .AddScoped<IProjectsReportDataSet, ProjectBudgetLinesDataSet>()
            .AddScoped<IProjectsReportDataSet, ProjectBudgetsDataSet>()
            .AddScoped<IProjectsReportDataSet, ChangeOrdersDataSet>();
    }
}

/// <summary>
/// Registers project templates: their pages, editor and menu item.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
public sealed class TemplatesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<ProjectTemplate, ProjectTemplateDisplayDriver>();
        services.AddNavigationProvider<ProjectTemplatesAdminMenu>();
    }
}

/// <summary>
/// Imports project templates with a recipe step.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class TemplatesRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<ProjectTemplatesRecipeStep>();
    }
}

/// <summary>
/// Exports project templates with a deployment step.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class TemplatesDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<ProjectTemplatesDeploymentSource, ProjectTemplatesDeploymentStep, SummaryDeploymentStepDisplayDriver<ProjectTemplatesDeploymentStep>>();
    }
}

/// <summary>
/// Describes the project templates recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class TemplatesRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ProjectTemplatesRecipeStepSchema>();
        services.AddDeploymentStepSchema<ProjectTemplatesDeploymentStepSchema>();
    }
}

/// <summary>
/// Starts workflows when project templates change, and makes projects from them in tasks.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class TemplatesWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<ProjectTemplateChangedEvent, ProjectsEventDisplayDriver<ProjectTemplateChangedEvent>>();
        services.AddActivity<CreateProjectFromTemplateTask, ProjectsTaskDisplayDriver<CreateProjectFromTemplateTask>>();
        services.AddActivity<SetProjectTemplateActiveTask, ProjectsTaskDisplayDriver<SetProjectTemplateActiveTask>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<ProjectTemplate>, ProjectTemplateWorkflowHandler>());
    }
}

/// <summary>
/// Describes the project template workflow activities to CrestApps Recipes.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class TemplatesWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<ProjectTemplateChangedEventSchema>()
            .AddWorkflowActivitySchema<CreateProjectFromTemplateTaskSchema>()
            .AddWorkflowActivitySchema<SetProjectTemplateActiveTaskSchema>();
    }
}

/// <summary>
/// Turns the labor section of an accepted estimate into a project, when Estimates is on.
/// </summary>
[Feature(ProjectsConstants.Features.Templates)]
[RequireFeatures(InvoicingConstants.Features.Estimates)]
public sealed class EstimatesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddEstimateConversionTarget<ProjectEstimateConversionTarget>();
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

/// <summary>
/// The projects of a customer's accounts in the client portal.
/// </summary>
[Feature(ProjectsConstants.Features.Portal)]
public sealed class PortalStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.TryAddScoped<CrestApps.OrchardCore.Projects.Core.Services.ProjectPortalService>();
}

/// <summary>
/// Holds each signed-in customer to a number of change order decisions in the client portal, through Orchard Core's
/// Rate Limits, as the e-mailed approval decision page is held.
/// </summary>
[Feature(ProjectsConstants.Features.Portal)]
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class PortalRateLimitsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<global::OrchardCore.RateLimits.RateLimitsOptions>(options => options.AddGroupRateLimit(
            Controllers.ProjectPortalController.DecisionRateLimitGroup,
            global::OrchardCore.RateLimits.RateLimitPartitionHelpers.CreateFixedWindowPolicy(
                Controllers.ProjectPortalController.DecisionRateLimitGroup,
                Controllers.ProjectPortalController.DecisionsPerTenMinutes,
                TimeSpan.FromMinutes(10),
                global::OrchardCore.RateLimits.RateLimitPartitionHelpers.GetClientPartitionKey)));
}
