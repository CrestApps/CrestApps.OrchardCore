using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync.BackgroundTasks;
using CrestApps.OrchardCore.AccountingSync.Core.Indexes;
using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Deployments;
using CrestApps.OrchardCore.AccountingSync.Drivers;
using CrestApps.OrchardCore.AccountingSync.Endpoints;
using CrestApps.OrchardCore.AccountingSync.Migrations;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Navigation;
using CrestApps.OrchardCore.AccountingSync.Recipes;
using CrestApps.OrchardCore.AccountingSync.Reports;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.AccountingSync.Workflows;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Webhooks.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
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
using OrchardCore.RateLimits;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.AccountingSync;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options =>
        {
            options.Collections.Add(AccountingSyncConstants.CollectionName);
            options.Collections.Add(AccountingSyncConstants.LogCollectionName);
        });

        services.AddAccountingSyncCore();

        // The mappings' rules, in the feature that carries their recipe step, so recipes and the editor enforce the same set.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AccountingMapping>, AccountingMappingHandler>());
        services.AddHttpContextAccessor();
        services.AddIntegrationPermissions();
        services.AddPermissionProvider<AccountingSyncPermissionsProvider>();
        services.AddIndexProvider<AccountingMappingIndexProvider>();
        services.AddIndexProvider<AccountingSyncEntryIndexProvider>();
        services.AddDataMigration<AccountingSyncMigrations>();
        services.AddDisplayDriver<AccountingMapping, AccountingMappingDisplayDriver>();
        services.AddDisplayDriver<AccountingSyncEntry, AccountingSyncEntryDisplayDriver>();
        services.AddSiteDisplayDriver<AccountingSyncSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(AccountingSyncConstants.SettingsGroupId, AccountingSyncPermissions.ManageIntegrations);
        services.AddNavigationProvider<AccountingSyncAdminMenu>();
        services.AddSingleton<IBackgroundTask, AccountingSyncBackgroundTask>();
        services.AddSingleton<IBackgroundTask, AccountingPrepaidUsageBackgroundTask>();
        services.AddWebhookSignatureValidator(AccountingWebhookEndpoint.Sha256Base64);

        // The mapping editor's customer picker searches the parties of the site's features.
        services.AddPartyDirectory();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddAccountingWebhookEndpoint();
        routes.AddAccountingRecordSearchEndpoints();
    }
}

/// <summary>
/// Holds each sending address to a number of accounting webhooks a minute (behind a proxy, set up Reverse Proxy so it is
/// the sender's address, not the proxy's). The feature depends on Rate Limits, so the limit always applies.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options.AddGroupRateLimit(
            AccountingWebhookEndpoint.RateLimitGroup,
            RateLimitPartitionHelpers.CreateFixedWindowPerIpPolicy(AccountingWebhookEndpoint.RateLimitGroup, AccountingWebhookEndpoint.RequestsPerMinute, TimeSpan.FromMinutes(1))));
}

[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<AccountingMappingsRecipeStep>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AccountingMappingsDeploymentSource, AccountingMappingsDeploymentStep, SummaryDeploymentStepDisplayDriver<AccountingMappingsDeploymentStep>>();
    }
}

[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AccountingMappingsRecipeStepSchema>();
        services.AddDeploymentStepSchema<AccountingMappingsDeploymentStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, AccountingSyncSettingsSchema>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AccountingDocumentExportedEvent, AccountingSyncEventDisplayDriver<AccountingDocumentExportedEvent>>();
        services.AddActivity<AccountingPaymentImportedEvent, AccountingSyncEventDisplayDriver<AccountingPaymentImportedEvent>>();
        services.AddActivity<AccountingSyncFailedEvent, AccountingSyncEventDisplayDriver<AccountingSyncFailedEvent>>();
        services.AddActivity<AccountingMappingChangedEvent, AccountingSyncEventDisplayDriver<AccountingMappingChangedEvent>>();
        services.AddActivity<ExportToAccountingTask, AccountingSyncTaskDisplayDriver<ExportToAccountingTask>>();
        services.AddActivity<RetryAccountingSyncTask, AccountingSyncTaskDisplayDriver<RetryAccountingSyncTask>>();
        services.AddAccountingSyncObserver<AccountingSyncWorkflowObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AccountingMapping>, AccountingMappingWorkflowHandler>());
    }
}

[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<AccountingDocumentExportedEventSchema>()
            .AddWorkflowActivitySchema<AccountingPaymentImportedEventSchema>()
            .AddWorkflowActivitySchema<AccountingSyncFailedEventSchema>()
            .AddWorkflowActivitySchema<AccountingMappingChangedEventSchema>()
            .AddWorkflowActivitySchema<ExportToAccountingTaskSchema>()
            .AddWorkflowActivitySchema<RetryAccountingSyncTaskSchema>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<AccountingSyncDataSource>()
            .AddScoped<IAccountingSyncReportDataSet, AccountingSyncLogDataSet>()
            .AddScoped<IAccountingSyncReportDataSet, AccountingSyncLogAmountsDataSet>();
    }
}

internal sealed class AccountingSyncPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        AccountingSyncPermissions.ManageAccountingSync,
        AccountingSyncPermissions.ViewAccountingSyncLog,
        AccountingSyncPermissions.ViewAccountingFinancials,
    ];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_allPermissions);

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
