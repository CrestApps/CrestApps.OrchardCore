using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Drivers;
using CrestApps.OrchardCore.Integrations.Rmm.Endpoints;
using CrestApps.OrchardCore.Integrations.Rmm.Migrations;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Navigation;
using CrestApps.OrchardCore.Integrations.Rmm.NinjaOne;
using CrestApps.OrchardCore.Integrations.Rmm.Portability;
using CrestApps.OrchardCore.Integrations.Rmm.Reports;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.RateLimits;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// Registers RMM connections, account mappings, alerts and devices, their pages and the webhook endpoint.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(RmmConstants.CollectionName));
        services.AddRmmCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RmmConnection>, RmmConnectionHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RmmAccountMapping>, RmmAccountMappingHandler>());
        services.AddEgressGuardedHttpClient(RmmConstants.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(60));
        services.AddPermissionProvider<RmmPermissionsProvider>();
        services.AddIndexProvider<RmmConnectionIndexProvider>();
        services.AddIndexProvider<RmmAccountMappingIndexProvider>();
        services.AddIndexProvider<RmmAlertIndexProvider>();
        services.AddIndexProvider<RmmDeviceIndexProvider>();
        services.AddDataMigration<RmmMigrations>();
        services.AddDisplayDriver<RmmConnection, RmmConnectionDisplayDriver>();
        services.AddDisplayDriver<RmmAccountMapping, RmmAccountMappingDisplayDriver>();
        services.AddDisplayDriver<RmmAlert, RmmAlertDisplayDriver>();
        services.AddNavigationProvider<RmmAdminMenu>();
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddRmmWebhookEndpoint();
}

/// <summary>
/// Holds each sending address to a number of RMM webhooks a minute (behind a proxy, set up Reverse Proxy so it is the
/// sender's address, not the proxy's). The feature depends on Rate Limits, so the limit always applies.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options.AddGroupRateLimit(
            RmmWebhookEndpoint.RateLimitGroup,
            RateLimitPartitionHelpers.CreateFixedWindowPerIpPolicy(RmmWebhookEndpoint.RateLimitGroup, RmmWebhookEndpoint.RequestsPerMinute, TimeSpan.FromMinutes(1))));
}

/// <summary>
/// The NinjaOne provider.
/// </summary>
[Feature(RmmConstants.Features.NinjaOne)]
public sealed class NinjaOneStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRmmProvider<NinjaOneRmmProvider>();
}

/// <summary>
/// With Assets on, RMM devices become assets through asset discovery, and an alert's ticket is linked to its device's
/// asset.
/// </summary>
[RequireFeatures(AssetsConstants.Features.Discovery)]
public sealed class AssetsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAssetDiscoverySource<RmmAssetDiscoverySource>();
        services.AddRmmObserver<RmmAlertAssetLinker>();
    }
}

/// <summary>
/// With Agreements on, an agreement's recurring line can bill per RMM device of its account.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddAdditionQuantitySource<RmmDeviceQuantitySource>();
}

/// <summary>
/// Imports RMM connections and account mappings with recipe steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<RmmConnectionsRecipeStep>();
        services.AddRecipeExecutionStep<RmmAccountMappingsRecipeStep>();
    }
}

/// <summary>
/// Exports RMM connections and account mappings with deployment steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<RmmConnectionsDeploymentSource, RmmConnectionsDeploymentStep, SummaryDeploymentStepDisplayDriver<RmmConnectionsDeploymentStep>>();
        services.AddDeployment<RmmAccountMappingsDeploymentSource, RmmAccountMappingsDeploymentStep, SummaryDeploymentStepDisplayDriver<RmmAccountMappingsDeploymentStep>>();
    }
}

/// <summary>
/// Describes the RMM recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, RmmConnectionsRecipeStepSchema>();
        services.AddScoped<IRecipeStep, RmmAccountMappingsRecipeStepSchema>();
        services.AddDeploymentStepSchema<RmmConnectionsDeploymentStepSchema>();
        services.AddDeploymentStepSchema<RmmAccountMappingsDeploymentStepSchema>();
    }
}

/// <summary>
/// Starts workflows on RMM alerts, syncs and record changes, and syncs or maps from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<RmmAlertRaisedEvent, RmmEventDisplayDriver<RmmAlertRaisedEvent>>();
        services.AddActivity<RmmAlertClearedEvent, RmmEventDisplayDriver<RmmAlertClearedEvent>>();
        services.AddActivity<RmmDevicesSyncedEvent, RmmEventDisplayDriver<RmmDevicesSyncedEvent>>();
        services.AddActivity<RmmConnectionChangedEvent, RmmEventDisplayDriver<RmmConnectionChangedEvent>>();
        services.AddActivity<RmmAccountMappingChangedEvent, RmmEventDisplayDriver<RmmAccountMappingChangedEvent>>();
        services.AddActivity<SyncRmmDevicesTask, RmmTaskDisplayDriver<SyncRmmDevicesTask>>();
        services.AddActivity<MapRmmOrganizationTask, RmmTaskDisplayDriver<MapRmmOrganizationTask>>();
        services.AddRmmObserver<RmmWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RmmConnection>, RmmConnectionWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RmmAccountMapping>, RmmAccountMappingWorkflowHandler>());
    }
}

/// <summary>
/// Describes the RMM workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<RmmAlertRaisedEventSchema>()
            .AddWorkflowActivitySchema<RmmAlertClearedEventSchema>()
            .AddWorkflowActivitySchema<RmmDevicesSyncedEventSchema>()
            .AddWorkflowActivitySchema<RmmConnectionChangedEventSchema>()
            .AddWorkflowActivitySchema<RmmAccountMappingChangedEventSchema>()
            .AddWorkflowActivitySchema<SyncRmmDevicesTaskSchema>()
            .AddWorkflowActivitySchema<MapRmmOrganizationTaskSchema>();
    }
}

/// <summary>
/// Exposes RMM alerts and devices as the RMM data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<RmmReportDataSource>()
            .AddScoped<IRmmReportDataSet, RmmAlertsDataSet>()
            .AddScoped<IRmmReportDataSet, RmmDevicesDataSet>();
    }
}

/// <summary>
/// Provides the integrations permission.
/// </summary>
internal sealed class RmmPermissionsProvider : IPermissionProvider
{
    /// <inheritdoc/>
    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult<IEnumerable<Permission>>([RmmPermissions.ManageIntegrations]);

    /// <inheritdoc/>
    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        =>
        [
            new PermissionStereotype
            {
                Name = global::OrchardCore.OrchardCoreConstants.Roles.Administrator,
                Permissions = [RmmPermissions.ManageIntegrations],
            },
        ];
}
