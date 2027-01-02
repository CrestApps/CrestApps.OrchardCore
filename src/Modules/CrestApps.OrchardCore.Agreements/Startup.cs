using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Deployments;
using CrestApps.OrchardCore.Agreements.Drivers;
using CrestApps.OrchardCore.Agreements.Migrations;
using CrestApps.OrchardCore.Agreements.Navigation;
using CrestApps.OrchardCore.Agreements.Recipes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Reports;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Agreements;

/// <summary>
/// Agreements with accounts: their store, pages, life cycle, recipe and deployment steps, and the Agreements tab of an
/// account.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // Agreements post hours and amounts, which bind the same in every culture.
        services.AddInvariantNumberInputs();

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(AgreementsConstants.CollectionName));
        services.AddAgreementsCore();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Agreement>, AgreementHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AgreementType>, AgreementTypeHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<AgreementAmendment>, AgreementAmendmentHandler>());

        // Lets the features that extend agreements, such as a billing feature, hear about a saved agreement.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Agreement>, AgreementObserversHandler>());
        services.AddPermissionProvider<AgreementsPermissionsProvider>();

        // How much of their agreements accounts have used, and which end soon, as signals of the account's health.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAccountHealthSignalProvider, AgreementHealthSignalProvider>());

        // The accounts whose agreements a user may see: every account, or the ones they look after (plan 16.2).
        services.TryAddScoped<IAgreementAccessService, AgreementAccessService>();

        // Agreements as a record kind, so any module picks one with the shared record picker.
        services.AddRecordSource<AgreementRecordSource>();
        services.AddIndexProvider<AgreementIndexProvider>();
        services.AddIndexProvider<AgreementTypeIndexProvider>();
        services.AddIndexProvider<AgreementCoverageIndexProvider>();
        services.AddIndexProvider<AgreementAmendmentIndexProvider>();
        services.AddDisplayDriver<Agreement, AgreementLifecycleDisplayDriver>();
        services.AddDisplayDriver<Agreement, AgreementAmendmentDisplayDriver>();
        services.AddRecipeExecutionStep<AgreementAmendmentsRecipeStep>();
        services.AddScoped<IRecipeStep, AgreementAmendmentsRecipeStepSchema>();
        services.AddDeployment<AgreementAmendmentsDeploymentSource, AgreementAmendmentsDeploymentStep, AgreementAmendmentsDeploymentStepDisplayDriver>();
        services.AddDeploymentStepSchema<AgreementAmendmentsDeploymentStepSchema>();
        services.AddScoped<AgreementCoverageFilterNames>();
        services.AddScoped<AgreementCoverageChoices>();
        services.AddDisplayDriver<Agreement, AgreementCoverageDisplayDriver>();
        services.AddDisplayDriver<Agreement, AgreementAdditionsDisplayDriver>();
        services.AddDisplayDriver<AgreementType, AgreementTypeDisplayDriver>();
        services.AddDataMigration<AgreementsMigrations>();
        services.TryAddScoped<IAgreementShapeState, AgreementShapeState>();
        services.AddResumableStep<AgreementEntitlementsStep>();
        services.AddDisplayDriver<Agreement, AgreementDisplayDriver>();
        services.AddDisplayDriver<Agreement, AgreementHoursDisplayDriver>();
        services.AddDisplayDriver<Agreement, AgreementEntitlementsDisplayDriver>();
        services.AddNavigationProvider<AgreementsAdminMenu>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, AgreementsBackgroundTask>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, AgreementNoticesBackgroundTask>());
        services.AddScoped<IContentDisplayDriver, AccountAgreementsDisplayDriver>();

        services.AddRecipeExecutionStep<AgreementsRecipeStep>();
        services.AddScoped<IRecipeStep, AgreementsRecipeStepSchema>();
        services.AddDeployment<AgreementsDeploymentSource, AgreementsDeploymentStep, AgreementsDeploymentStepDisplayDriver>();
        services.AddDeploymentStepSchema<AgreementsDeploymentStepSchema>();
        services.AddRecipeExecutionStep<AgreementTypesRecipeStep>();
        services.AddScoped<IRecipeStep, AgreementTypesRecipeStepSchema>();
        services.AddDeployment<AgreementTypesDeploymentSource, AgreementTypesDeploymentStep, AgreementTypesDeploymentStepDisplayDriver>();
        services.AddDeploymentStepSchema<AgreementTypesDeploymentStepSchema>();
    }
}

/// <summary>
/// With Notifications on, the account's manager hears when an agreement passes 80% and 100% of its hours or is about to
/// end.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class AgreementNotificationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IAgreementObserver, AgreementAccountManagerNotifier>();
        services.AddScoped<IAgreementShapeReportObserver, AgreementShapeReportNotifier>();
        services.AddNotificationType(
            AgreementsConstants.NotificationTypes.Hours,
            LocalizationSource.Create<AgreementNotificationsStartup>("Agreement hours"),
            type => type.Description = LocalizationSource.Create<AgreementNotificationsStartup>("When an agreement of an account you manage has used 80% or all of its hours."));
        services.AddNotificationType(
            AgreementsConstants.NotificationTypes.Ending,
            LocalizationSource.Create<AgreementNotificationsStartup>("Agreements ending"),
            type => type.Description = LocalizationSource.Create<AgreementNotificationsStartup>("When an agreement of an account you manage is about to end."));
    }
}

/// <summary>
/// With Reports on, the agreement reports under Reports: the hours of each agreement and when they run out, and the
/// burn-down of its hours against an even pace.
/// </summary>
[RequireFeatures(ReportsConstants.Feature)]
public sealed class AgreementReportsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<AgreementReportData>();
        services.AddDisplayDriver<ReportFilter, AgreementReportFilterDisplayDriver>();
        services
            .AddReport<AgreementUsageReport>()
            .AddReport<AgreementBurnDownReport>();
    }
}

/// <summary>
/// Provides the agreement permissions.
/// </summary>
internal sealed class AgreementsPermissionsProvider : IPermissionProvider
{
    private readonly IEnumerable<Permission> _allPermissions =
    [
        AgreementsPermissions.ManageAgreements,
        AgreementsPermissions.ViewAgreements,
        AgreementsPermissions.ViewAccountAgreements,
        AgreementsPermissions.ManageAgreementTypes,
        AgreementsPermissions.RenewAgreements,
        AgreementsPermissions.ViewAgreementFinancials,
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
/// Keeps agreements current: renews or expires the ones past their end, closes their periods that ended, and tells when
/// one is about to end or passes 80% and 100% of its hours.
/// </summary>
[BackgroundTask(
    Title = "Agreements",
    Schedule = "10 * * * *",
    Description = "Renews or expires agreements past their end, closes their periods that ended, and tells when one is about to end or passes 80% and 100% of its hours.",
    LockTimeout = 1_000,
    LockExpiration = 900_000)]
public sealed class AgreementsBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<CrestApps.OrchardCore.Agreements.Core.Services.AgreementLifecycle>().RunAsync(cancellationToken);
}

/// <summary>
/// Every two minutes: tells the features that listen to agreements what they couldn't be told at the time.
/// </summary>
[BackgroundTask(
    Title = "Agreement notices",
    Schedule = "*/2 * * * *",
    Description = "Tells the features that follow agreements about changes they couldn't be told of at the time.",
    LockTimeout = 3_000,
    LockExpiration = 600_000)]
internal sealed class AgreementNoticesBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<CrestApps.OrchardCore.Agreements.Core.Services.AgreementNotices>().TellDueAsync(cancellationToken);
}

/// <summary>
/// Registers agreements as a rate card scope, and keeps the work roles and rate cards coverage rules name from being
/// deleted.
/// </summary>
[RequireFeatures(RatesConstants.Features.Rates)]
public sealed class RatesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRateScope<AgreementRateScopeProvider>(RatesConstants.ScopeKinds.Agreement, LocalizationSource.Create<RatesStartup>("Agreement"), RateScopeOrders.Agreement);
        services.AddRateUsage<AgreementCoverageRateUsage>();
    }
}

/// <summary>
/// Lets coverage rules name a time window: inside or outside a Business Hours schedule's open hours.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.BusinessHours.BusinessHoursConstants.Features.BusinessHours)]
public sealed class BusinessHoursStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IAgreementTimeWindow, BusinessHoursTimeWindow>();
}

/// <summary>
/// Lets agreements with their entitlements be imported from a file through ContentTransfer, such as the contracts of the
/// system a provider moves from.
/// </summary>
[RequireFeatures(ContentTransferConstants.Feature.ModuleId)]
public sealed class ContentTransferStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddContentTransferImportTarget<CrestApps.OrchardCore.Agreements.ContentTransfer.AgreementsImportTarget>();
}
