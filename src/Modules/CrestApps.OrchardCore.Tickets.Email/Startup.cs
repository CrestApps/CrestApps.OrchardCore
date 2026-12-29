using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.BackgroundTasks;
using CrestApps.OrchardCore.Tickets.Email.Drivers;
using CrestApps.OrchardCore.Tickets.Email.Indexes;
using CrestApps.OrchardCore.Tickets.Email.Migrations;
using CrestApps.OrchardCore.Tickets.Email.Models;
using CrestApps.OrchardCore.Tickets.Email.Navigation;
using CrestApps.OrchardCore.Tickets.Email.Recipes;
using CrestApps.OrchardCore.Tickets.Email.Reports;
using CrestApps.OrchardCore.Tickets.Email.Services;
using CrestApps.OrchardCore.Tickets.Email.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Tickets.Email;

/// <summary>
/// Registers the Tickets E-mail feature: the e-mail address mappings and their pages, the intake that takes the mapped
/// addresses' mail into tickets, the threads, and the route that answers from the mailbox.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // The signed references use the tenant's keyed hash, whose key is kept in the tenant's database.
        services.AddTenantRemoteAddressProtector();

        services.AddDataMigration<TicketEmailMigrations>();
        services.AddIndexProvider<TicketSettingsRecordIndexProvider<TicketEmailAddress, TicketEmailAddressIndex>>();
        services.AddIndexProvider<TicketEmailThreadIndexProvider>();
        services.AddIndexProvider<TicketEmailMessageIndexProvider>();
        services.TryAddScoped<ICatalog<TicketEmailAddress>, TicketSettingsStore<TicketEmailAddress, TicketEmailAddressIndex>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEmailAddress>, TicketSettingsRecordHandler<TicketEmailAddress>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEmailAddress>, TicketEmailAddressHandler>());
        services.AddDisplayDriver<TicketEmailAddress, TicketEmailAddressDisplayDriver>();
        services.AddNavigationProvider<TicketEmailAdminMenu>();

        services.AddScoped<ITicketEmailThreads, TicketEmailThreads>();
        services.AddScoped<ITicketEmailPeople, TicketEmailPeople>();
        services.AddScoped<TicketEmailSenders>();
        services.AddScoped<TicketEmailReferences>();
        services.AddScoped<TicketEmailIntake>();
        services.AddScoped<IEmailInboundConsumer>(sp => sp.GetRequiredService<TicketEmailIntake>());
        services.AddScoped<IEmailQuarantineReleaseHandler, TicketEmailQuarantineReleaseHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITicketRequesterEmailRoute, TicketEmailRoute>());
        services.AddSingleton<IBackgroundTask, HeldTicketEmailBackgroundTask>();
    }
}

/// <summary>
/// Imports the e-mail address mappings with a recipe step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<TicketEmailAddressesRecipeStep>();
}

/// <summary>
/// Exports the e-mail address mappings with a deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<TicketEmailAddressesDeploymentSource, TicketEmailAddressesDeploymentStep, TicketEmailAddressesDeploymentStepDisplayDriver>();
}

/// <summary>
/// Describes the recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TicketEmailAddressesRecipeStepSchema>();
        services.AddDeploymentStepSchema<TicketEmailAddressesDeploymentStepSchema>();
    }
}

/// <summary>
/// Starts workflows when an e-mail address mapping changes and when an e-mail reaches a ticket, and turns a mapping on or
/// off from a task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<TicketEmailAddressChangedEvent, TicketEmailEventDisplayDriver<TicketEmailAddressChangedEvent>>();
        services.AddActivity<TicketEmailReceivedEvent, TicketEmailEventDisplayDriver<TicketEmailReceivedEvent>>();
        services.AddActivity<SetTicketEmailAddressEnabledTask, SetTicketEmailAddressEnabledTaskDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEmailAddress>, TicketEmailAddressWorkflowHandler>());
        services.AddScoped<ITicketEmailObserver, TicketEmailWorkflowObserver>();
    }
}

/// <summary>
/// Describes the workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<TicketEmailAddressChangedEventSchema>()
            .AddWorkflowActivitySchema<TicketEmailReceivedEventSchema>()
            .AddWorkflowActivitySchema<SetTicketEmailAddressEnabledTaskSchema>();
}

/// <summary>
/// Exposes the e-mail address mappings as the Ticket E-mail data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddDataSource<TicketEmailReportDataSource>()
            .AddScoped<ITicketEmailReportDataSet, TicketEmailAddressesDataSet>();
}
