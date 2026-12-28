using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Api;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Checkout.Core.Handlers;
using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Deployments;
using CrestApps.OrchardCore.Checkout.Drivers;
using CrestApps.OrchardCore.Checkout.Endpoints;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Indexes;
using CrestApps.OrchardCore.Checkout.Jobs;
using CrestApps.OrchardCore.Checkout.Migrations;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Navigation;
using CrestApps.OrchardCore.Checkout.Recipes;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Checkout.ViewModels;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.ResourceManagement;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Checkout;

/// <summary>
/// Registers the provider-agnostic checkout and payment framework services.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<GuestSessionTokenManager>();
        services.AddScoped<ICheckoutSessionStore, CheckoutSessionStore>();
        services.AddScoped<IStoreSetupStep, CurrencySetupStep>();
        services.AddScoped<ICheckoutSessionAnonymizer, CheckoutSessionAnonymizer>();
        services.AddScoped<IPaymentAttemptStore, PaymentAttemptStore>();
        services.AddScoped<IPaymentRefundStore, PaymentRefundStore>();

        // Money operations that failed and must be finished by hand, listed under Commerce > Payment Issues.
        services.AddPaymentIssues();
        services.AddDataMigration<PaymentIssueMigrations>()
            .AddIndexProvider<PaymentIssueIndexProvider>();
        services.AddScoped<ICheckoutReconciliationService, CheckoutReconciliationService>();
        services.AddScoped<ICheckoutEngine, DefaultCheckoutEngine>();
        services.AddScoped<IPaymentResolutionService, DefaultPaymentResolutionService>();
        services.AddScoped<ICheckoutPaymentProviderResolver, CheckoutPaymentProviderResolver>();
        services.AddScoped<ICheckoutRecurringPaymentProviderResolver, CheckoutRecurringPaymentProviderResolver>();

        // A site with no discounting registers no providers and the invoice is unchanged, so the seam costs
        // nothing until something uses it.
        services.AddScoped<ICheckoutDiscountService, DefaultCheckoutDiscountService>();

        // The coupon catalog is the discount provider shipped in the box. It is registered here rather than
        // in its own feature because the discount seam is worth nothing without at least one thing using it.
        // Coupons live in their own YesSql collection, so the collection must be declared for its document
        // table to exist. Without it the coupon catalog throws on the first read.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(CheckoutConstants.CouponCollectionName));

        services.AddDataMigration<CouponMigrations>()
            .AddIndexProvider<CouponIndexProvider>()
            .AddIndexProvider<CouponCodeIndexProvider>()
            .AddIndexProvider<CouponRedemptionIndexProvider>();

        services.AddScoped<ICouponStore, CouponStore>();
        services.AddScoped<CouponEditor>();
        services.AddScoped<CouponScopeEvaluator>();
        services.AddDisplayDriver<Coupon, CouponDisplayDriver>();
        services.AddDisplayDriver<CouponEditViewModel, CouponEditDisplayDriver>();
        services.AddScoped<ICheckoutDiscountProvider, CouponDiscountProvider>();
        services.AddScoped<ICheckoutHandler, CouponRedemptionCheckoutHandler>();
        services.AddScoped<ICheckoutHandler, DiscountLinkCheckoutHandler>();
        services.AddScoped<ICouponRedemptionService, CouponRedemptionService>();
        services.AddScoped<ICouponIssuer, DefaultCouponIssuer>();
        services.AddScoped<ICheckoutPaymentGate, CouponHoldPaymentGate>();

        // Balances such as gift cards and store credit pay after tax. The seam does nothing until a feature registers
        // an ICheckoutTenderProvider. Its gate runs after the coupons', so it holds what's left after a code comes off.
        services.AddScoped<ICheckoutTenderService, DefaultCheckoutTenderService>();
        services.AddScoped<CheckoutTenderChoices>();
        services.AddScoped<ICheckoutTenderLedger, CheckoutTenderLedger>();
        services.AddScoped<ICheckoutPaymentGate, TenderHoldPaymentGate>();
        services.AddScoped<ICheckoutHandler, TenderCheckoutHandler>();
        services.AddDataMigration<CheckoutTenderMigrations>()
            .AddIndexProvider<CheckoutTenderHoldIndexProvider>()
            .AddIndexProvider<BalanceLedgerEntryIndexProvider>();
        services.AddScoped<IBalanceLedgerArchive, BalanceLedgerArchive>();
        services.AddScoped<CheckoutCouponService>();
        services.AddDisplayDriver<CheckoutFlow, CouponCheckoutFlowDisplayDriver>();
        services.AddPermissionProvider<CheckoutPermissionsProvider>();
        services.AddNavigationProvider<CouponsAdminMenu>();
        services.AddSiteDisplayDriver<CheckoutSettingsDisplayDriver>();
        services.AddNavigationProvider<CheckoutSettingsAdminMenu>();
        services.AddSiteSettingsPermission(CheckoutConstants.SettingsGroupId, CheckoutPermissions.ManageCheckoutSettings);
        services.AddScoped<ICheckoutPaymentRefundProviderResolver, CheckoutPaymentRefundProviderResolver>();
        services.AddScoped<ICheckoutRefundService, DefaultCheckoutRefundService>();
        services.AddScoped<ICheckoutRefundReconciliationService, DefaultCheckoutRefundReconciliationService>();
        services.AddScoped<IPaymentEvent, RefundReconciliationPaymentEventHandler>();
        services.AddScoped<IPaymentAttemptLimiter, PaymentAttemptLimiter>();
        services.AddScoped<PaymentSessionCache>();
        services.AddScoped<CheckoutInvoiceBuilder>();
        services.AddScoped<ICheckoutHandler, PaymentCheckoutHandler>();
        services.AddJob<CheckoutReconciliationJob>(CheckoutReconciliationJob.Name, CheckoutReconciliationJob.Describe)
            .ReplaceBackgroundTask(CheckoutReconciliationJob.Name, "CrestApps.OrchardCore.Checkout.Tasks.CheckoutReconciliationBackgroundTask");

        // The default tax service is a no-op. The Taxation integration feature replaces it with a
        // taxation-aware implementation when the Taxation feature is enabled. It is only a fallback: the order the
        // two startups run in depends on which other features are on, and adding it unconditionally after the
        // taxation-aware one would silently stop every checkout charging tax.
        services.TryAddScoped<ICheckoutTaxService, NullCheckoutTaxService>();

        services.AddDataMigration<CheckoutMigrations>()
            .AddIndexProvider<CheckoutSessionIndexProvider>()
            .AddIndexProvider<PaymentAttemptIndexProvider>()
            .AddIndexNumberReading()
            .AddIndexProvider<PaymentRefundIndexProvider>()
            .AddIndexProvider<CheckoutSessionCustomerIndexProvider>()
            .AddIndexProvider<CustomerPaymentMethodIndexProvider>();
        services.AddResumableStep<CustomerPaymentMethodOwnerStep>();

        // The payment methods parties kept for charges made without them, filled by every checkout that keeps one and by
        // the payment methods page, and the parties whose methods pay what a party owes.
        services.AddScoped<ISavedPaymentMethodStore, SavedPaymentMethodStore>();
        services.AddScoped<IPaymentMethodOwnerResolver, DefaultPaymentMethodOwnerResolver>();

        // The storefront page where the people who pay for a party, such as an account's billing admins, manage its
        // saved payment methods, and its entries in the account menu.
        services.AddPartyDirectory();
        services.AddScoped<PartyPaymentMethodsAccess>();
        services.AddScoped<PaymentMethodSetupLinks>();
        services.AddNavigationProvider<PartyPaymentMethodsAccountMenu>();
        services.AddScoped<ICheckoutHandler, SavedPaymentMethodCheckoutHandler>();
        services.AddScoped<ICommercePersonalDataContributor, SavedPaymentMethodPersonalDataContributor>();

        services.AddScoped<ICommercePersonalDataContributor, CheckoutPersonalDataContributor>();
        services.AddScoped<ICommercePersonalDataContributor, CouponPersonalDataContributor>();

        // The codes issued to one address (ICouponIssuer, such as a mailing list's welcome code) are that person's data.
        services.AddScoped<ICommercePersonalDataContributor, IssuedCouponCodePersonalDataContributor>();

        // The public checkout experience: the flow chrome, the payment step, and the client resources.
        services.AddDisplayDriver<CheckoutFlow, DefaultCheckoutFlowDisplayDriver>();
        services.AddDisplayDriver<CheckoutFlow, PaymentStepCheckoutFlowDisplayDriver>();
        services.AddTransient<IConfigureOptions<ResourceManagementOptions>, CheckoutResourceManagementOptionsConfiguration>();
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder builder, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddCheckoutPaymentEndpoints();
}

/// <summary>
/// Sets coupons from a recipe.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class CouponRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<CouponsStep>();
}

/// <summary>
/// Exports coupons in a deployment plan.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class CouponDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<CouponsDeploymentSource, CouponsDeploymentStep, CouponsDeploymentStepDisplayDriver>();
}

[Feature(CheckoutConstants.Features.Api)]
public sealed class ApiStartup : StartupBase
{
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.MapCheckoutApi();
        routes.MapCouponAdminApi();
    }
}
