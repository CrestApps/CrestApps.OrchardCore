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
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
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
