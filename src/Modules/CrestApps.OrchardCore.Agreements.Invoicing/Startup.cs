using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Drivers;
using CrestApps.OrchardCore.Agreements.Invoicing.Indexes;
using CrestApps.OrchardCore.Agreements.Invoicing.Migrations;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Navigation;
using CrestApps.OrchardCore.Agreements.Invoicing.Recipes;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Workflows;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings.Deployment;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Agreements.Invoicing;

/// <summary>
/// Bills agreements: the terms they may have with it on, the services, the settings and the Billing card of an agreement.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // Money entitlements are drawn by billable items, so Invoicing's Billing feature says that it bills them.
        services.AddAgreementBilling(options =>
        {
            options.PricedTopUps = true;
            options.Milestones = true;
        });

        services.AddScoped<AgreementBillingStore>();
        services.AddScoped<AgreementBillingReader>();
        services.AddScoped<AgreementPaymentSetup>();
        services.AddScoped<AgreementPaymentStandingReader>();
        services.AddScoped<AgreementBillingWork>();
        services.AddScoped<AgreementBillingReleases>();
        services.AddScoped<AgreementProductTax>();
        services.AddScoped<AgreementBillingPlans>();
        services.AddScoped<AgreementBillingInvoices>();
        services.AddScoped<AgreementBillingCredits>();
        services.AddScoped<AgreementBillingPayments>();
        services.AddScoped<IAgreementBillingService, AgreementBillingService>();
        services.AddScoped<IAgreementBillingForecaster, AgreementBillingForecaster>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRecurringPlanSource, AgreementRecurringPlanSource>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementObserver, AgreementChangesObserver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementTopUpCharger, AgreementTopUpCharger>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementTermsValidator, AgreementBillingTermsValidator>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementProfitabilitySource, AgreementBillingProfitabilitySource>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IInvoiceObserver, AgreementInvoicesObserver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Invoice>, AgreementInvoiceHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITransactionEventHandler, AgreementChargesHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITransactionChargeHold, AgreementChargeHold>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBillableCoverage, AgreementTimeCoverage>());
        services.AddAgreementPartDescriber<AgreementBillingPartDescriber>();
        services.AddIndexProvider<AgreementBillingIndexProvider>();
        services.AddDataMigration<AgreementBillingMigrations>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, AgreementBillingBackgroundTask>());

        services.AddDisplayDriver<Agreement, AgreementBillingDisplayDriver>();
        services.AddSiteDisplayDriver<AgreementBillingSettingsDisplayDriver>();
        services.AddPermissionProvider<AgreementInvoicingPermissionsProvider>();
        services.AddSiteSettingsPermission(AgreementInvoicingConstants.SettingsGroupId, AgreementInvoicingPermissions.ManageAgreementBillingSettings);
        services.AddNavigationProvider<AgreementBillingSettingsAdminMenu>();
    }
}

/// <summary>
/// Offers a draft agreement as what a section of an accepted estimate is turned into.
/// </summary>
[RequireFeatures(InvoicingConstants.Features.Estimates)]
public sealed class EstimatesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddEstimateConversionTarget<AgreementEstimateConversionTarget>();
}

/// <summary>
/// Lets billing group the work it invoices by agreement.
/// </summary>
[RequireFeatures(InvoicingConstants.Features.Billing)]
public sealed class BillingStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddInvoiceGroupingPolicy<AgreementInvoiceGroupingPolicy>();
}

/// <summary>
/// Gives the accounting sync the prepaid revenue of block-hours and retainer agreements.
/// </summary>
[RequireFeatures(AccountingSyncConstants.Features.AccountingSync)]
public sealed class AccountingSyncStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddPrepaidRevenueSource<AgreementPrepaidRevenueSource>();
}

/// <summary>
/// Starts workflows when the billing of an agreement needs someone, and lets them ask how its payments stand.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AgreementPaymentSetupMissingEvent, AgreementBillingEventDisplayDriver<AgreementPaymentSetupMissingEvent>>();
        services.AddActivity<AgreementPaymentSetupCompletedEvent, AgreementBillingEventDisplayDriver<AgreementPaymentSetupCompletedEvent>>();
        services.AddActivity<AgreementOverdueEvent, AgreementBillingEventDisplayDriver<AgreementOverdueEvent>>();
        services.AddActivity<AgreementPaymentsCurrentEvent, AgreementBillingEventDisplayDriver<AgreementPaymentsCurrentEvent>>();
        services.AddActivity<CheckAgreementPaymentsTask, CheckAgreementPaymentsTaskDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementBillingObserver, AgreementBillingWorkflowObserver>());
    }
}

/// <summary>
/// Describes the workflow events and the task to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddWorkflowActivitySchema<AgreementPaymentSetupMissingEventSchema>()
            .AddWorkflowActivitySchema<AgreementPaymentSetupCompletedEventSchema>()
            .AddWorkflowActivitySchema<AgreementOverdueEventSchema>()
            .AddWorkflowActivitySchema<AgreementPaymentsCurrentEventSchema>()
            .AddWorkflowActivitySchema<CheckAgreementPaymentsTaskSchema>();
    }
}

/// <summary>
/// Describes the settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipeSchemasStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, AgreementBillingSettingsSchema>();
}

/// <summary>
/// Exports the settings with a deployment step; Orchard Core's <c>Settings</c> recipe step imports them. How an agreement
/// is collected travels with the agreement.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddSiteSettingsPropertyDeploymentStep<AgreementBillingSettings, DeploymentStartup>(
            S => S["Agreement billing settings"],
            S => S["How new agreements are collected, their payment term, and whether invoices are sent and unused days credited."]);
}
