using CrestApps.OrchardCore.Core.ModelBinding;
using OrchardCore.RateLimits;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Commerce.Core;
using CrestApps.OrchardCore.Commerce.Webhooks;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Orders.Api;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Handlers;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Customers;
using CrestApps.OrchardCore.Orders.Drivers;
using CrestApps.OrchardCore.Orders.Endpoints;
using CrestApps.OrchardCore.Orders.Handlers;
using CrestApps.OrchardCore.Orders.Jobs;
using CrestApps.OrchardCore.Orders.Migrations;
using CrestApps.OrchardCore.Orders.Navigation;
using CrestApps.OrchardCore.Orders.Reports;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Orders.ViewModels;
using CrestApps.OrchardCore.Orders.Workflows;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Products.Core.Feeds;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Fluid;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Orders;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();

        // Orders live in their own YesSql collection, which has to be declared for its documents to be stored.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(OrderConstants.CollectionName));
        services.AddDataMigration<OrderMigrations>()
            .AddDataMigration<UnpaidOrderBudgetsMigrations>()
            .AddIndexProvider<OrderIndexProvider>()
            .AddResumableStep<UnpaidOrderBudgetsStep>();

        services.AddScoped<IOrderStore, OrderStore>();
        services.AddRecordSource<OrderRecordSource>();
        services.AddNumberSequence();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<OrderNotesUpgrade>();
        services.AddResumableStep<OrderNotesStep>();
        services.AddResumableStep<OrderCurrencyStep>();
        services.AddTimelineAccessProvider<OrderTimelineAccess>();
        services.AddScoped<IStoreSetupStep, TestOrderSetupStep>();

        // Unpaid orders whose checkout ended without them hearing of it are canceled.
        services.AddScoped<AbandonedOrderSweeper>();
        services.AddJob<AbandonedOrdersJob>(AbandonedOrdersJob.Name, AbandonedOrdersJob.Describe)
            .ReplaceBackgroundTask(AbandonedOrdersJob.Name, "CrestApps.OrchardCore.Orders.BackgroundTasks.AbandonedOrdersBackgroundTask");

        services.AddScoped<ICheckoutHandler, OrderCheckoutHandler>();

        // An order opened from its pay link on two devices is paid by one checkout only.
        services.AddScoped<ICheckoutPaymentGate, OrderPaymentGate>();

        // An order stored without a currency gets the one on record, before the handlers after it read it. No payment begins
        // for one that has none.
        services.AddScoped<OrderLineCurrencies>();
        services.AddScoped<OrderCurrencyIssues>();
        services.AddScoped<OrderCurrencyService>();
        services.AddScoped(serviceProvider => new Lazy<OrderCurrencyService>(serviceProvider.GetRequiredService<OrderCurrencyService>));
        services.AddScoped(serviceProvider => new Lazy<IEnumerable<IOrderDocumentSender>>(serviceProvider.GetServices<IOrderDocumentSender>));
        services.AddScoped<IOrderEventHandler, OrderCurrencyEventHandler>();

        // Wrong gift card codes, order lookups and accounts made from an order are limited per network (and per e-mail).

        services

            .AddAttemptPolicy(OrderConstants.AttemptPolicies.GiftCardCode, 5, TimeSpan.FromMinutes(10), blockDuration: TimeSpan.FromMinutes(30))

            .AddSharedNetworkAttemptPolicy(OrderConstants.AttemptPolicies.GiftCardCodeProxy, OrderConstants.AttemptPolicies.GiftCardCode, 50, TimeSpan.FromMinutes(30), countsFailures: true)

            .AddAttemptPolicy(OrderConstants.AttemptPolicies.OrderLookupNetwork, 10, TimeSpan.FromMinutes(10))

            .AddAttemptPolicy(OrderConstants.AttemptPolicies.OrderLookupEmail, 5, TimeSpan.FromHours(1))

            .AddAttemptPolicy(OrderConstants.AttemptPolicies.OrderCreateAccount, 5, TimeSpan.FromHours(1))

            .AddSharedNetworkAttemptPolicy(OrderConstants.AttemptPolicies.OrderCreateAccountProxy, OrderConstants.AttemptPolicies.OrderCreateAccount, 120, TimeSpan.FromHours(1));


        // An order paid later delivers what it held back once its transaction is paid, or once the installment plan that
        // replaced it is.
        services.AddScoped<ITransactionEventHandler, OrderPaymentSettledTransactionHandler>();
        services.AddScoped<IInstallmentPlanEventHandler, OrderPaymentSettledTransactionHandler>();

        // Two balances of one order paid at the same moment: the order is looked at again after each is committed.
        services.AddScoped<OrderPaymentSettledTransactionHandler>();
        services.AddScoped<OrderSettlementRecheck>();
        services.AddScoped<ICheckoutHandler, OrderConfirmationCheckoutHandler>();
        services.AddScoped<OrderConfirmationEmailBuilder>();
        services.AddScoped<OrderLinksEmailBuilder>();
        services.AddScoped<DraftOrderService>();

        // The Sales Summary dashboard widget. Its driver reads the orders through OrderReportReader, which the Reports and
        // Payroll features register too, so it is registered here for the widget to work with those features off.
        services.TryAddScoped<OrderReportReader>();
        services.AddDataMigration<Dashboard.SalesSummaryWidgetMigrations>()
            .AddContentPart<Dashboard.SalesSummaryPart>()
            .UseDisplayDriver<Dashboard.SalesSummaryPartDisplayDriver>();
        services.AddScoped<QuoteService>();
        services.AddScoped<ICartActionProvider, QuoteCartActionProvider>();
        services.AddSignedLinks();
        services.AddScoped<IOrderLinkService, OrderLinkService>();
        services.AddScoped<OrderPayLinks>();
        services.AddDisplayDriver<CheckoutFlow, OrderConfirmationDisplayDriver>();

        services.AddPermissionProvider<OrderPermissionsProvider>();
        services.AddNavigationProvider<OrdersAdminMenu>();
        services.AddNavigationProvider<OrdersAccountMenu>();
        services.AddSingleton<OrderAccountClaims>();
        services.AddScoped<CheckoutRecoveryLinks>();
        services.AddScoped<CheckoutRecoveryService>();
        services.AddJob<CheckoutRecoveryJob>(CheckoutRecoveryJob.Name, CheckoutRecoveryJob.Describe)
            .ReplaceBackgroundTask(CheckoutRecoveryJob.Name, "CrestApps.OrchardCore.Orders.BackgroundTasks.CheckoutRecoveryBackgroundTask");
        services.AddDisplayDriver<Order, OrderDisplayDriver>();
        services.AddDisplayDriver<DraftOrderEditViewModel, DraftOrderEditDisplayDriver>();
        services.AddNavigationProvider<OrderSettingsAdminMenu>();
        services.AddSiteDisplayDriver<OrderSettingsDisplayDriver>();
        services.AddSiteDisplayDriver<OrderEmailTemplateSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(OrderEmailTemplateSettingsDisplayDriver.GroupId, OrderPermissions.ManageOrders);
        services.AddCommerceEmailSender()
            .AddCommerceEmailKind(OrderEmailKinds.Confirmation, LocalizationSource.Create<Startup>("Order confirmation"), LocalizationSource.Create<Startup>("{{ OrderUrl }}: the order's page, for a guest."))
            .AddCommerceEmailKind(OrderEmailKinds.Invoice, LocalizationSource.Create<Startup>("Order to pay (sent by staff)"), LocalizationSource.Create<Startup>("{{ PayUrl }}: where the buyer pays."))
            .AddCommerceEmailKind(OrderEmailKinds.Quote, LocalizationSource.Create<Startup>("Quote"), LocalizationSource.Create<Startup>("{{ PayUrl }}: where the buyer accepts it by paying."))
            .AddCommerceEmailKind(OrderEmailKinds.Recovery, LocalizationSource.Create<Startup>("Left checkout"), LocalizationSource.Create<Startup>("{{ RecoveryUrl }}: back to the checkout."));

        // The order bump on the payment step: one tick adds the product the store offers before paying.
        services.AddDisplayDriver<CheckoutFlow, OrderBumpCheckoutFlowDisplayDriver>();

        // Lets a role that holds only the manage orders permission open Settings > Commerce > Orders.
        services.AddSiteSettingsPermission(OrderConstants.SettingsGroupId, OrderPermissions.ManageOrders);

        // A canceled order gives back its coupon uses, and coupons can be limited to some products and categories.
        services.AddScoped<IOrderEventHandler, OrderCouponEventHandler>();

        // What the store does to an order from its page, and the refunds it records wherever they were started.
        services.AddSingleton<OrderOperationScope>();
        services.AddScoped<OrderConfirmationSender>();
        services.AddScoped<OrderOperationsService>();
        services.AddScoped<OrderPayments>();
        services.AddScoped<OrderOpenCheckouts>();
        services.AddScoped<IOrderOperationsService>(sp => sp.GetRequiredService<OrderOperationsService>());
        services.AddScoped<IOrderRefunder, OrderRefunder>();
        services.AddScoped<IOrderRequestService, OrderRequestService>();
        services.AddScoped<CartCheckoutService>();

        // The order's invoice and packing slip, to print.
        services.AddScoped<OrderDocumentBuilder>();
        services.AddScoped<IPaymentRefundHandler, OrderRefundRecorder>();

        // A dispute reported by a gateway is recorded on its order, and shown on its page and in the orders list.
        services.AddScoped<CrestApps.OrchardCore.Payments.IPaymentEvent, OrderDisputeRecorder>();
        services.AddDisplayDriver<Order, OrderDisputesDisplayDriver>();

        // The fraud rating of an order's payment, kept on the order, shown on its page and in the orders list.
        services.AddScoped<ICheckoutHandler, OrderPaymentRiskCheckoutHandler>();
        services.AddDisplayDriver<Order, OrderPaymentRiskDisplayDriver>();
        services.AddScoped<ICheckoutReferenceDescriber, OrderCheckoutReferenceDescriber>();
        services.AddScoped<CouponItemLookup>();
        services.AddDisplayDriver<Coupon, CouponItemLimitsDisplayDriver>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddCouponItemSearchEndpoints();
}

/// <summary>
/// Adds the order reports to Reports > Commerce.
/// </summary>
/// <summary>
/// Adds the Orders tab to an account's page.
/// </summary>
/// <summary>
/// Takes orders into the Customers privacy and retention actions: erasing or exporting a customer covers their orders,
/// merging a guest moves their orders, and guest orders are anonymized when the retention window runs out.
/// </summary>
[RequireFeatures(CustomersConstants.Features.Customers)]
public sealed class CustomersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<OrderAnonymizer>();
        services.AddScoped<ICustomerMergeHandler, OrderCustomerMergeHandler>();
        services.AddScoped<ICustomerPrivacyHandler, OrderCustomerPrivacyHandler>();
        services.AddScoped<IGuestRetentionHandler, OrderGuestRetentionHandler>();
    }
}

[RequireFeatures(AccountsConstants.Feature)]
public sealed class AccountsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IContentDisplayDriver, AccountOrdersTabDisplayDriver>();
}

[RequireFeatures(ReportsConstants.Feature)]
public sealed class ReportsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<OrderReportReader>();
        services.AddScoped<ProductCategoryNames>();
        services
            .AddReport<OrderSalesReport>()
            .AddReport<OrderCategorySalesReport>()
            .AddReport<OrderCustomersReport>()
            .AddReport<OrderCohortsReport>()
            .AddReport<CheckoutConversionReport>()
            .AddReport<OrderProductSalesReport>()
            .AddReport<OrderCountrySalesReport>()
            .AddReport<OrderTaxReport>()
            .AddReport<OrderVatOssReport>()
            .AddReport<OrderDiscountsReport>()
            .AddReport<OrderRefundsReport>()
            .AddReport<OrderDisputesReport>()
            .AddReport<UnfulfilledOrdersReport>();
    }
}

/// <summary>
/// Tells the people who manage orders when a paid order was sold over capacity, in Orchard's notification center.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class NotificationsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddNotificationType(
            OrderConstants.OversoldNotificationType,
            LocalizationSource.Create<NotificationsStartup>("Order sold over capacity"),
            type => type.Description = LocalizationSource.Create<NotificationsStartup>("When a paid order was sold over what was left, such as a buyer who paid after their hold ran out."));
        services.AddScoped<IOrderEventHandler, OrderOversoldNotificationHandler>();
    }
}

/// <summary>
/// Starts workflows when orders are paid, canceled, refunded and sold over capacity.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<OrderPaidEvent, OrderEventDisplayDriver<OrderPaidEvent>>();
        services.AddActivity<OrderCanceledEvent, OrderEventDisplayDriver<OrderCanceledEvent>>();
        services.AddActivity<OrderRefundedEvent, OrderEventDisplayDriver<OrderRefundedEvent>>();
        services.AddActivity<OrderOversoldEvent, OrderEventDisplayDriver<OrderOversoldEvent>>();
        services.AddScoped<IOrderEventHandler, OrderWorkflowHandler>();
    }
}

/// <summary>
/// Returns: buyers ask, the store approves, receives, restocks and refunds or exchanges.
/// </summary>
[Feature(OrderConstants.Features.Returns)]
public sealed class ReturnsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<OrderReturnMigrations>()
            .AddIndexProvider<OrderReturnIndexProvider>();
        services.AddResumableStep<OrderReturnCurrencyStep>();
        services.AddScoped<IOrderReturnStore, OrderReturnStore>();
        services.AddScoped<OrderReturnService>();
        services.AddScoped<OrderReturnEmailSender>();
        services.AddCommerceEmailKind(OrderEmailKinds.Return, LocalizationSource.Create<ReturnsStartup>("Return"), LocalizationSource.Create<ReturnsStartup>("{{ ReturnNumber }}, {{ ReturnStatus }} and {{ OrderUrl }}."));
        services.AddDisplayDriver<Order, OrderReturnsDisplayDriver>();
        services.AddDisplayDriver<OrderReturn, OrderReturnDisplayDriver>();
        services.AddSiteDisplayDriver<ReturnSettingsDisplayDriver>();

        // Lets a role with Manage orders, but no site-settings permission, open Settings > Commerce > Returns.
        services.AddSiteSettingsPermission(OrderConstants.ReturnsSettingsGroupId, OrderPermissions.ManageOrders);
        services.AddNavigationProvider<ReturnsAdminMenu>();
    }
}

/// <summary>
/// Gift cards: sold as products, issued by hand, and paying toward checkouts after tax.
/// </summary>
[Feature(OrderConstants.Features.GiftCards)]
public sealed class GiftCardsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<GiftCardMigrations>()
            .AddIndexProvider<GiftCardIndexProvider>()
            .AddIndexNumberReading();
        services.AddScoped<IGiftCardStore, GiftCardStore>();
        services.AddScoped<GiftCardService>();
        services.AddScoped<GiftCardEmailSender>();
        services.AddCommerceEmailKind(OrderEmailKinds.GiftCard, LocalizationSource.Create<GiftCardsStartup>("Gift card"), LocalizationSource.Create<GiftCardsStartup>("{{ Code }}, {{ Amount }}, {{ RecipientName }} and {{ Message }}."));
        services.AddScoped<GiftCardTenderProvider>();
        services.AddScoped<ICheckoutTenderProvider>(serviceProvider => serviceProvider.GetRequiredService<GiftCardTenderProvider>());
        services.AddScoped<IOrderEventHandler, GiftCardOrderEventHandler>();
        services.AddContentPart<GiftCardPart>()
            .UseDisplayDriver<GiftCardPartDisplayDriver>();
        services.AddDisplayDriver<GiftCard, GiftCardDisplayDriver>();
        services.AddDisplayDriver<GiftCardCreateViewModel, GiftCardCreateDisplayDriver>();
        services.AddDisplayDriver<GiftCardEditViewModel, GiftCardEditDisplayDriver>();
        services.AddScoped<GiftCardCheckoutService>();
        services.AddDisplayDriver<CheckoutFlow, GiftCardCheckoutFlowDisplayDriver>();
        services.AddPermissionProvider<GiftCardPermissionsProvider>();
        services.AddNavigationProvider<GiftCardsAdminMenu>();
    }
}

[Feature(OrderConstants.Features.Api)]
public sealed class ApiStartup : StartupBase
{
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.MapOrderCheckoutApi();
        routes.MapOrderAccountApi();
        routes.MapOrderAdminApi();
    }
}

[Feature(OrderConstants.Features.Api)]
[RequireFeatures(OrderConstants.Features.Returns)]
public sealed class ReturnsApiStartup : StartupBase
{
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.MapOrderReturnsAccountApi();
}

[Feature(OrderConstants.Features.Api)]
[RequireFeatures(OrderConstants.Features.GiftCards)]
public sealed class GiftCardsApiStartup : StartupBase
{
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.MapGiftCardCheckoutApi();
}

/// <summary>
/// Tells webhooks about orders when the Commerce Webhooks feature is on.
/// </summary>
[RequireFeatures(CommerceConstants.Features.Webhooks)]
public sealed class WebhooksStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IOrderEventHandler, OrderWebhookEventHandler>();
        services.AddWebhookEvent(CommerceWebhookEvents.OrderCreated, "Order placed", "Orders");
        services.AddWebhookEvent(CommerceWebhookEvents.OrderPaid, "Order paid", "Orders");
        services.AddWebhookEvent(CommerceWebhookEvents.OrderCanceled, "Order canceled", "Orders");
        services.AddWebhookEvent(CommerceWebhookEvents.OrderRefunded, "Order refunded", "Orders");
    }
}

/// <summary>
/// Gives product feed items the store's return window and exchanges when Product Feeds is on.
/// </summary>
[Feature(OrderConstants.Features.Returns)]
[RequireFeatures(ProductConstants.Feature.Feeds)]
public sealed class ReturnsProductFeedsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IProductFeedItemContributor, ReturnsProductFeedContributor>();
}
