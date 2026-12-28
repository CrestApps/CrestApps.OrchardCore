using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.PublicForms;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Resources.Deployments;
using CrestApps.OrchardCore.Resources.Endpoints;
using CrestApps.OrchardCore.Resources.Migrations;
using CrestApps.OrchardCore.Resources.PublicForms;
using CrestApps.OrchardCore.Resources.Recipes;
using CrestApps.OrchardCore.Resources.Reports;
using CrestApps.OrchardCore.Resources.Services;
using CrestApps.OrchardCore.Resources.Workflows;
using CrestApps.OrchardCore.YesSql.Core.Records;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Resources;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddResourceConfiguration<ResourceManagementOptionsConfiguration>();

        // The filters at the end of an admin list's toolbar, with an alternate per list.
        services.AddShapeTableProvider<AdminListFiltersShapeTableProvider>();
        services.AddRecordDirectory();
        services.AddPartyDirectory();

        // Typed links between records of any modules: the collection, its index and its table, kept here beside the
        // record picker so every module that links records shares them.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(RecordLinkConstants.CollectionName));
        services.AddDataMigration<RecordLinkMigrations>()
            .AddIndexProvider<RecordLinkIndexProvider>();
        services.AddRecordLinks();
        services.AddPermissionProvider<RecordLinkPermissionProvider>();
    }

    /// <inheritdoc />
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddRecordSearchEndpoint();
        routes.AddPartySearchEndpoint();
        routes.AddSessionEndpoints();
    }
}

/// <summary>
/// Makes content items a record kind, so modules can link to them.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ContentsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecordSource<ContentItemRecordSource>();
    }
}

/// <summary>
/// Makes Orchard Core's ReCaptcha the challenge of every public form (<see cref="IPublicFormChallenge"/>), once its
/// keys are set.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.ReCaptcha)]
public sealed class ReCaptchaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPublicFormChallenge, ReCaptchaPublicFormChallenge>());
    }
}

/// <summary>
/// Starts workflows when people link and unlink records, and links and unlinks them from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class RecordLinkWorkflowsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<RecordLinkCreatedEvent, RecordLinkEventDisplayDriver<RecordLinkCreatedEvent>>();
        services.AddActivity<RecordLinkRemovedEvent, RecordLinkEventDisplayDriver<RecordLinkRemovedEvent>>();
        services.AddActivity<LinkRecordsTask, RecordLinkTaskDisplayDriver<LinkRecordsTask>>();
        services.AddActivity<UnlinkRecordsTask, RecordLinkTaskDisplayDriver<UnlinkRecordsTask>>();
        services.AddRecordLinkObserver<RecordLinkWorkflowObserver>();
    }
}

/// <summary>
/// Describes the record link workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class RecordLinkWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<RecordLinkCreatedEventSchema>()
            .AddWorkflowActivitySchema<RecordLinkRemovedEventSchema>()
            .AddWorkflowActivitySchema<LinkRecordsTaskSchema>()
            .AddWorkflowActivitySchema<UnlinkRecordsTaskSchema>();
    }
}

/// <summary>
/// Imports record links with a recipe step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecordLinkRecipesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<RecordLinksRecipeStep>();
    }
}

/// <summary>
/// Exports record links with a deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class RecordLinkDeploymentStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<RecordLinksDeploymentSource, RecordLinksDeploymentStep, RecordLinksDeploymentStepDisplayDriver>();
    }
}

/// <summary>
/// Describes the record links recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecordLinkRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, RecordLinksRecipeStepSchema>();
        services.AddDeploymentStepSchema<RecordLinksDeploymentStepSchema>();
    }
}

/// <summary>
/// Adds the Record links data source for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class RecordLinkDataSourcesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataSource<RecordLinksReportDataSource>();
        services.AddScoped<IRecordLinksReportDataSet, RecordLinksReportDataSet>();
    }
}
