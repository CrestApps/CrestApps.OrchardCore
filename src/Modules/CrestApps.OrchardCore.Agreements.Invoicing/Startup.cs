using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Drivers;
using CrestApps.OrchardCore.Agreements.Invoicing.Indexes;
using CrestApps.OrchardCore.Agreements.Invoicing.Migrations;
using CrestApps.OrchardCore.Agreements.Invoicing.Navigation;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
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

namespace CrestApps.OrchardCore.Agreements.Invoicing;

/// <summary>
/// Bills agreements: the terms they may have with it on, the services, the settings and the Billing card of an agreement.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // Money entitlements stay off: they are drawn by work charged to an agreement in money, so the feature that charges
        // it, such as Time Approval, turns them on.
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
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementProfitabilitySource, AgreementBillableItemsProfitabilitySource>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IInvoiceObserver, AgreementInvoicesObserver>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Invoice>, AgreementInvoiceHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITransactionEventHandler, AgreementChargesHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITransactionChargeHold, AgreementChargeHold>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBillableCoverage, AgreementTimeCoverage>());
        services.AddInvoiceGroupingPolicy<AgreementInvoiceGroupingPolicy>();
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
