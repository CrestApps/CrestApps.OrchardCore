using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.ModelBinding;
using OrchardCore.Settings.Deployment;
using OrchardCore.RateLimits;
using OrchardCore.Environment.Shell.Configuration;
using CrestApps.OrchardCore.Throttling;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Commerce;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using CrestApps.OrchardCore.Checkout.Navigation;
using CrestApps.OrchardCore.Checkout.Migrations;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Handlers;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Indexes;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Drivers;
using CrestApps.OrchardCore.Checkout.Endpoints;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Checkout.Tasks;
using CrestApps.OrchardCore.Checkout.Deployments;
using CrestApps.OrchardCore.Checkout.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Recipes;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using CrestApps.OrchardCore.Checkout.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.ResourceManagement;
using OrchardCore.Settings;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.Checkout.ViewModels;

namespace CrestApps.OrchardCore.Checkout;

/// <summary>
/// Registers the provider-agnostic checkout and payment framework services.
/// </summary>
public sealed class Startup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The tenant's configuration, which can override attempt policies by name.</param>
    public Startup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();

        services.TryAddScoped<GuestSessionTokenManager>();
        services.AddScoped<ICheckoutSessionStore, CheckoutSessionStore>();
        services.AddScoped<IStoreSetupStep, CurrencySetupStep>();
        services.AddScoped<IStoreSetupStep, ProtectPaymentsSetupStep>();
        services.AddScoped<ICheckoutSessionAnonymizer, CheckoutSessionAnonymizer>();
        services.AddScoped<IPaymentAttemptStore, PaymentAttemptStore>();
        services.AddScoped<IPaymentRefundStore, PaymentRefundStore>();

        // Money operations that failed and must be finished by hand, listed under Commerce > Payment Issues.
        services.AddPaymentIssues();
        services.AddDataMigration<PaymentIssueMigrations>()
            .AddIndexProvider<PaymentIssueIndexProvider>();
        services.AddScoped<ICheckoutReconciliationService, CheckoutReconciliationService>();
        services.AddScoped<ICheckoutEngine, DefaultCheckoutEngine>();
        services.AddScoped<CheckoutPaymentRecorders>();

        // An edit sets aside a payment begun for the old total, so the buyer pays the new one.
        services.AddScoped<ICheckoutPaymentReleaseService, CheckoutPaymentReleaseService>();

        // A record paid by checkout (an order, a transaction) is paid by one checkout at a time.
        services.AddScoped<ICheckoutPaymentHoldService, CheckoutPaymentHoldService>();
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
        services.AddSignedLinks();
        services.AddScoped<ICheckoutHandler, DiscountLinkCheckoutHandler>();
        services.AddScoped<ICouponRedemptionService, CouponRedemptionService>();
        services.AddScoped<ICouponIssuer, DefaultCouponIssuer>();
        // A test provider beside the live ones is only for people who may use it.
        services.AddScoped<ITestPaymentAccess, TestPaymentAccess>();
        services.AddScoped<ICheckoutPaymentGate, TestPaymentAccessGate>();

        // The card-testing protection runs before any hold: a refused payment holds no coupon use or balance.
        services.AddScoped<IPaymentDeclineRecorder, PaymentDeclineRecorder>();
        services.AddScoped<ICheckoutPaymentGate, PaymentVelocityGate>();
        services.AddSiteDisplayDriver<PaymentProtectionSettingsDisplayDriver>();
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
        // A provider that confirms the card in the browser (Stripe) reports a decline only by webhook; it counts there.
        services.AddScoped<IPaymentEvent, CardDeclinePaymentEventHandler>();
        services.AddScoped<ILiveCheckoutLookup, LiveCheckoutLookup>();
        services.AddScoped<BlockedPaymentCanceler>();
        services.AddScoped<IPaymentDeclineBlockHandler, BlockedPayerPaymentsBlockHandler>();
        services.AddScoped<IPaymentFollowUpScheduler, AfterResponsePaymentFollowUpScheduler>();
        // The attempt policies are always on and need no middleware: card testing and code guessing are stopped whether
        // or not Orchard Core's Rate Limits feature is enabled. Each can be overridden by name in configuration.
        AddAttemptPolicies(services);

#pragma warning disable CS0618 // The obsolete limiter stays registered for one release for code outside this repository.
        services.AddAttemptPolicy(PaymentAttemptLimiter.LegacyPolicyName, 20, TimeSpan.FromMinutes(5));
        services.AddScoped<IPaymentAttemptLimiter, PaymentAttemptLimiter>();
#pragma warning restore CS0618
        services.AddScoped<PaymentSessionCache>();
        services.AddScoped<CheckoutInvoiceBuilder>();
        services.AddScoped<ICheckoutHandler, PaymentCheckoutHandler>();
        services.AddSingleton<IBackgroundTask, CheckoutReconciliationBackgroundTask>();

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

    private void AddAttemptPolicies(IServiceCollection services)
    {
        services
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginNetwork, 30, TimeSpan.FromMinutes(10))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginSite, 120, TimeSpan.FromMinutes(10))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginProxy, 120, TimeSpan.FromMinutes(10))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentBeginCheckout, 8, TimeSpan.FromHours(24))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineNetwork, 5, TimeSpan.FromMinutes(30), blockDuration: TimeSpan.FromMinutes(30))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineSite, 15, TimeSpan.FromMinutes(30), blockDuration: TimeSpan.FromMinutes(30))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineCustomer, 5, TimeSpan.FromHours(1), blockDuration: TimeSpan.FromHours(1))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineAgentPlatform, 50, TimeSpan.FromMinutes(30), blockDuration: TimeSpan.FromMinutes(30))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineStore, 30, TimeSpan.FromMinutes(10), blockDuration: TimeSpan.FromMinutes(30))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineAttempt, 3, TimeSpan.FromHours(24), blockDuration: TimeSpan.FromHours(24))
            // Stripe redelivers an event for up to three days.
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentDeclineEvent, 1, TimeSpan.FromDays(3))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentStatus, 120, TimeSpan.FromMinutes(5))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.PaymentStatusNetwork, 600, TimeSpan.FromMinutes(5))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.CheckoutStartNetwork, 60, TimeSpan.FromHours(1))
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.CouponCode, 10, TimeSpan.FromMinutes(10), blockDuration: TimeSpan.FromMinutes(10))
            .AddSharedNetworkAttemptPolicy(CheckoutConstants.AttemptPolicies.CouponCodeProxy, CheckoutConstants.AttemptPolicies.CouponCode, 100, TimeSpan.FromMinutes(10), countsFailures: true)
            .AddAttemptPolicy(CheckoutConstants.AttemptPolicies.CouponCodeAgentPlatform, 100, TimeSpan.FromMinutes(10), blockDuration: TimeSpan.FromMinutes(10))
            .AddAttemptPolicyOverrides(_shellConfiguration.GetSection(AttemptLimitOptions.SectionName));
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
