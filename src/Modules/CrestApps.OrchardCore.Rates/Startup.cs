using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Rates.Api;
using CrestApps.OrchardCore.Rates.AuditTrail;
using CrestApps.OrchardCore.Rates.ContentTransfer;
using CrestApps.OrchardCore.Rates.Core.Indexes;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Deployments;
using CrestApps.OrchardCore.Rates.Drivers;
using CrestApps.OrchardCore.Rates.Migrations;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Navigation;
using CrestApps.OrchardCore.Rates.Recipes;
using CrestApps.OrchardCore.Rates.Reports;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Rates.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.ContentManagement.Display.ContentDisplay;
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

namespace CrestApps.OrchardCore.Rates;

/// <summary>
/// Registers work roles and rate cards, their pages and the rate resolver.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(RatesConstants.CollectionName));
        services.AddRatesCore();

        // The rules of work roles and rate cards belong to the feature that imports them, so a recipe and the editor
        // check the same set.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<WorkRole>, WorkRoleHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RateCard>, RateCardHandler>());
        services.AddHttpContextAccessor();
        services.AddPermissionProvider<RatesPermissionsProvider>();
        services.AddIndexProvider<WorkRoleIndexProvider>();
        services.AddIndexProvider<RateCardIndexProvider>();
        services.AddDataMigration<RatesMigrations>();
        services.AddDisplayDriver<WorkRole, WorkRoleDisplayDriver>();
        services.AddDisplayDriver<RateCard, RateCardDisplayDriver>();
        services.AddDisplayDriver<StaffMember, StaffWorkRoleDisplayDriver>();
        services.AddPartyDirectory();
        services.AddRateScope<PartyRateScopeProvider>(RatesConstants.ScopeKinds.Party, LocalizationSource.Create<Startup>("Account"), RateScopeOrders.Party);
        services.AddTimeEntryDefaultsProvider<StaffWorkRoleTimeEntryDefaults>();
        services.AddScoped<ITimeEntryWorkRoles, TimeEntryWorkRoles>();
        services.AddNavigationProvider<RatesAdminMenu>();
    }
}

/// <summary>
/// Imports work roles and rate cards with recipe steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<WorkRolesRecipeStep>();
        services.AddRecipeExecutionStep<RateCardsRecipeStep>();
    }
}

/// <summary>
/// Exports work roles and rate cards with deployment steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<WorkRolesDeploymentSource, WorkRolesDeploymentStep, SummaryDeploymentStepDisplayDriver<WorkRolesDeploymentStep>>();
        services.AddDeployment<RateCardsDeploymentSource, RateCardsDeploymentStep, SummaryDeploymentStepDisplayDriver<RateCardsDeploymentStep>>();
    }
}

/// <summary>
/// Describes the Rates recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, WorkRolesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, RateCardsRecipeStepSchema>();
        services.AddDeploymentStepSchema<WorkRolesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<RateCardsDeploymentStepSchema>();
    }
}

/// <summary>
/// Starts workflows when work roles and rate cards change, and changes them from tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<WorkRoleChangedEvent, RatesEventDisplayDriver<WorkRoleChangedEvent>>();
        services.AddActivity<SetWorkRoleActiveTask, RatesTaskDisplayDriver<SetWorkRoleActiveTask>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<WorkRole>, WorkRoleWorkflowHandler>());
        services.AddActivity<RateCardChangedEvent, RatesEventDisplayDriver<RateCardChangedEvent>>();
        services.AddActivity<SetRateCardStatusTask, RatesTaskDisplayDriver<SetRateCardStatusTask>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RateCard>, RateCardWorkflowHandler>());
    }
}

/// <summary>
/// Describes the Rates workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<WorkRoleChangedEventSchema>()
            .AddWorkflowActivitySchema<SetWorkRoleActiveTaskSchema>()
            .AddWorkflowActivitySchema<RateCardChangedEventSchema>()
            .AddWorkflowActivitySchema<SetRateCardStatusTaskSchema>();
    }
}

/// <summary>
/// Writes changes to work roles and rate cards to the Audit Trail.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, RatesAuditTrailEvents>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<WorkRole>, WorkRoleAuditTrailHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RateCard>, RateCardAuditTrailHandler>());
    }
}

/// <summary>
/// Exposes rate cards and work roles as the Rates data source, for reports and data pipelines. It holds bill rates only.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<RatesReportDataSource>()
            .AddScoped<IRatesReportDataSet, RateCardRegisterDataSet>()
            .AddScoped<IRatesReportDataSet, WorkRolesDataSet>();
    }
}

/// <summary>
/// Shows the rate cards of an account in the Service tab of its page.
/// </summary>
[RequireFeatures(AccountsConstants.Feature)]
public sealed class AccountsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentDisplayDriver, AccountRateCardsDisplayDriver>();
    }
}

/// <summary>
/// Lets rate cards be imported from a file through ContentTransfer.
/// </summary>
[RequireFeatures(ContentTransferConstants.Feature.ModuleId)]
public sealed class ContentTransferStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentTransferImportTarget<RateCardsImportTarget>();
    }
}

/// <summary>
/// Provides the Rates permissions.
/// </summary>
internal sealed class RatesPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        RatesPermissions.ManageRates,
        RatesPermissions.ViewBillRates,
        RatesPermissions.ViewCostRates,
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
/// Maps the rates JSON API, <c>api/rates/v1</c>.
/// </summary>
[Feature(RatesConstants.Features.Api)]
public sealed class ApiStartup : StartupBase
{
    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.MapRatesApi();
}
