using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Tickets.Core;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Reports.DataSources;
using CrestApps.OrchardCore.Tickets.Workflows;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// Registers the ticket templates: the records and their index, the service that opens tickets from them, the pages
/// under Service Desk &gt; Templates and the permission.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
public sealed class TemplatesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<TicketTemplatesMigrations>()
            .AddIndexProvider<TicketSettingsRecordIndexProvider<TicketTemplate, TicketTemplateIndex>>();
        services.AddTicketTemplates();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketTemplate>, TicketSettingsRecordHandler<TicketTemplate>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketTemplate>, TicketTemplateHandler>());
        services.AddDisplayDriver<TicketTemplate, TicketTemplateDisplayDriver>();
        services.AddPermissionProvider<TicketTemplatesPermissionProvider>();
        services.AddNavigationProvider<TicketTemplatesAdminMenu>();
    }
}

/// <summary>
/// The ticket template workflow events and the Create Ticket From Template task.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class TemplatesWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketTemplate>, TicketTemplateWorkflowHandler>());
        services.AddActivity<TicketTemplateCreatedEvent, TicketRecordEventDisplayDriver<TicketTemplateCreatedEvent>>();
        services.AddActivity<TicketTemplateUpdatedEvent, TicketRecordEventDisplayDriver<TicketTemplateUpdatedEvent>>();
        services.AddActivity<TicketTemplateDeletedEvent, TicketRecordEventDisplayDriver<TicketTemplateDeletedEvent>>();
        services.AddActivity<CreateTicketFromTemplateTask, TicketTaskDisplayDriver<CreateTicketFromTemplateTask>>();
    }
}

/// <summary>
/// The schemas of the ticket template workflow activities.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class TemplatesWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<TicketTemplateCreatedEventSchema>()
            .AddWorkflowActivitySchema<TicketTemplateUpdatedEventSchema>()
            .AddWorkflowActivitySchema<TicketTemplateDeletedEventSchema>()
            .AddWorkflowActivitySchema<CreateTicketFromTemplateTaskSchema>();
}

/// <summary>
/// The TicketTemplates recipe step.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class TemplatesRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<TicketTemplatesRecipeStep>();
}

/// <summary>
/// The ticket templates deployment step.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class TemplatesDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<TicketTemplatesDeploymentSource, TicketTemplatesDeploymentStep, SummaryDeploymentStepDisplayDriver<TicketTemplatesDeploymentStep>>();
}

/// <summary>
/// The schemas of the ticket templates recipe and deployment steps.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class TemplatesRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TicketTemplatesRecipeStepSchema>();
        services.AddDeploymentStepSchema<TicketTemplatesDeploymentStepSchema>();
    }
}

/// <summary>
/// The ticket templates data set of the Tickets data source.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class TemplatesDataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ITicketReportDataSet, TicketTemplatesReportDataSet>();
}

/// <summary>
/// Declares the Manage ticket templates permission.
/// </summary>
internal sealed class TicketTemplatesPermissionProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _permissions = [TicketsPermissions.ManageTicketTemplates];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_permissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        => [new PermissionStereotype { Name = OrchardCoreConstants.Roles.Administrator, Permissions = _permissions }];
}

/// <summary>
/// Adds Templates to the Service Desk menu, beside Desks, Statuses and Priorities.
/// </summary>
internal sealed class TicketTemplatesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public TicketTemplatesAdminMenu(IStringLocalizer<TicketTemplatesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Service desk"], serviceDesk => serviceDesk
            .Add(S["Templates"], S["Templates"].PrefixPosition("6"), templates => templates
                .Id("ticketTemplates")
                .Action("Index", "TicketTemplates", TicketsConstants.Features.Tickets)
                .Permission(TicketsPermissions.ManageTicketTemplates)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
