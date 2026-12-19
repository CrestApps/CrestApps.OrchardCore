using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Tickets.Core;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Reports.DataSources;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// Registers recurring tickets: the schedules and their index, the service and background task that run them, the pages
/// under Service Desk &gt; Recurring Tickets and the permission.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
public sealed class RecurringStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<RecurringTicketsMigrations>()
            .AddIndexProvider<RecurringTicketScheduleIndexProvider>();
        services.AddRecurringTickets();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RecurringTicketSchedule>, TicketSettingsRecordHandler<RecurringTicketSchedule>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RecurringTicketSchedule>, RecurringTicketScheduleHandler>());
        services.AddDisplayDriver<RecurringTicketSchedule, RecurringTicketScheduleDisplayDriver>();
        services.AddPermissionProvider<RecurringTicketsPermissionProvider>();
        services.AddNavigationProvider<RecurringTicketsAdminMenu>();
        services.AddSingleton<IBackgroundTask, RecurringTicketsBackgroundTask>();
    }
}

/// <summary>
/// The recurring ticket workflow events and tasks.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class RecurringWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RecurringTicketSchedule>, RecurringTicketScheduleWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRecurringTicketObserver, RecurringTicketWorkflowObserver>());
        services.AddActivity<RecurringTicketScheduleCreatedEvent, TicketRecordEventDisplayDriver<RecurringTicketScheduleCreatedEvent>>();
        services.AddActivity<RecurringTicketScheduleUpdatedEvent, TicketRecordEventDisplayDriver<RecurringTicketScheduleUpdatedEvent>>();
        services.AddActivity<RecurringTicketScheduleDeletedEvent, TicketRecordEventDisplayDriver<RecurringTicketScheduleDeletedEvent>>();
        services.AddActivity<RecurringTicketCreatedEvent, TicketRecordEventDisplayDriver<RecurringTicketCreatedEvent>>();
        services.AddActivity<RecurringTicketSkippedEvent, TicketRecordEventDisplayDriver<RecurringTicketSkippedEvent>>();
        services.AddActivity<RunRecurringTicketScheduleTask, TicketTaskDisplayDriver<RunRecurringTicketScheduleTask>>();
        services.AddActivity<SetRecurringTicketScheduleTask, TicketTaskDisplayDriver<SetRecurringTicketScheduleTask>>();
    }
}

/// <summary>
/// The schemas of the recurring ticket workflow activities.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class RecurringWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<RecurringTicketScheduleCreatedEventSchema>()
            .AddWorkflowActivitySchema<RecurringTicketScheduleUpdatedEventSchema>()
            .AddWorkflowActivitySchema<RecurringTicketScheduleDeletedEventSchema>()
            .AddWorkflowActivitySchema<RecurringTicketCreatedEventSchema>()
            .AddWorkflowActivitySchema<RecurringTicketSkippedEventSchema>()
            .AddWorkflowActivitySchema<RunRecurringTicketScheduleTaskSchema>()
            .AddWorkflowActivitySchema<SetRecurringTicketScheduleTaskSchema>();
}

/// <summary>
/// The RecurringTicketSchedules recipe step.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecurringRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<RecurringTicketSchedulesRecipeStep>();
}

/// <summary>
/// The recurring tickets deployment step.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class RecurringDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<RecurringTicketSchedulesDeploymentSource, RecurringTicketSchedulesDeploymentStep, SummaryDeploymentStepDisplayDriver<RecurringTicketSchedulesDeploymentStep>>();
}

/// <summary>
/// The schemas of the recurring tickets recipe and deployment steps.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecurringRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, RecurringTicketSchedulesRecipeStepSchema>();
        services.AddDeploymentStepSchema<RecurringTicketSchedulesDeploymentStepSchema>();
    }
}

/// <summary>
/// The recurring tickets data set of the Tickets data source.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class RecurringDataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ITicketReportDataSet, RecurringTicketSchedulesReportDataSet>();
}

/// <summary>
/// Opens the tickets of the recurring schedules' due occurrences.
/// </summary>
[BackgroundTask(
    Title = "Open recurring tickets",
    Schedule = "*/5 * * * *",
    Description = "Opens a ticket from its template for each due occurrence of the recurring ticket schedules, once per occurrence.",
    LockTimeout = 1_000,
    LockExpiration = 900_000)]
public sealed class RecurringTicketsBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var occurrences = await serviceProvider.GetRequiredService<IRecurringTicketService>().RunDueAsync(cancellationToken: cancellationToken);

            run.AddItems(occurrences.Count(occurrence => occurrence.TicketId is not null), "opened");
            run.AddItems(occurrences.Count(occurrence => occurrence.Skipped), "skipped");
        });
}

/// <summary>
/// Declares the Manage recurring tickets permission.
/// </summary>
internal sealed class RecurringTicketsPermissionProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _permissions = [TicketsPermissions.ManageRecurringTickets];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_permissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        => [new PermissionStereotype { Name = OrchardCoreConstants.Roles.Administrator, Permissions = _permissions }];
}

/// <summary>
/// Adds Recurring Tickets to the Service Desk menu, beside Desks, Statuses, Priorities and Templates.
/// </summary>
internal sealed class RecurringTicketsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public RecurringTicketsAdminMenu(IStringLocalizer<RecurringTicketsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Service desk"], serviceDesk => serviceDesk
            .Add(S["Recurring tickets"], S["Recurring tickets"].PrefixPosition("7"), recurring => recurring
                .Id("recurringTickets")
                .Action("Index", "RecurringTicketSchedules", TicketsConstants.Features.Tickets)
                .Permission(TicketsPermissions.ManageRecurringTickets)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
