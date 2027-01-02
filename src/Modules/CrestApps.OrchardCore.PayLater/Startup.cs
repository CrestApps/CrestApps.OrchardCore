using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.PayLater.Drivers;
using CrestApps.OrchardCore.PayLater.Handlers;
using CrestApps.OrchardCore.PayLater.Navigation;
using CrestApps.OrchardCore.PayLater.Services;
using CrestApps.OrchardCore.Transactions.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PayLater;

/// <summary>
/// Registers the offline Pay Later payment provider with the checkout framework, records its commitments
/// as outstanding transactions, and exposes the Pay Later settings.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();

        // When a Pay Later balance is due: the payer's own payment term, the one chosen for Pay Later, or a number of days.
        services.AddScoped<PayLaterDueDateResolver>();
        services.AddScoped<PayLaterCheckoutPaymentProvider>();
        services.AddScoped<ICheckoutPaymentProvider>(sp => sp.GetRequiredService<PayLaterCheckoutPaymentProvider>());
        services.AddScoped<ICheckoutRecurringPaymentProvider>(sp => sp.GetRequiredService<PayLaterCheckoutPaymentProvider>());
        services.AddScoped<OfflineCheckoutPaymentProvider>(sp => sp.GetRequiredService<PayLaterCheckoutPaymentProvider>());

        // Bank transfer and Cash on delivery are offline methods too, each off until the store turns it on.
        services.AddScoped<BankTransferCheckoutPaymentProvider>();
        services.AddScoped<IStoreSetupStep, OfflinePaymentsSetupStep>();
        services.AddScoped<ICheckoutPaymentProvider>(sp => sp.GetRequiredService<BankTransferCheckoutPaymentProvider>());
        services.AddScoped<OfflineCheckoutPaymentProvider>(sp => sp.GetRequiredService<BankTransferCheckoutPaymentProvider>());
        services.AddScoped<CashOnDeliveryCheckoutPaymentProvider>();
        services.AddScoped<ICheckoutPaymentProvider>(sp => sp.GetRequiredService<CashOnDeliveryCheckoutPaymentProvider>());
        services.AddScoped<OfflineCheckoutPaymentProvider>(sp => sp.GetRequiredService<CashOnDeliveryCheckoutPaymentProvider>());
        services.AddScoped<OfflinePaymentLookup>();
        services.AddDisplayDriver<CheckoutFlowPaymentMethod, OfflinePaymentMethodDisplayDriver>();
        services.AddDisplayDriver<CheckoutFlow, OfflinePaymentConfirmationDisplayDriver>();
        services.AddJob<PayLaterRenewalJob>(PayLaterRenewalJob.Name, PayLaterRenewalJob.Describe)
            .ReplaceBackgroundTask(PayLaterRenewalJob.Name, "CrestApps.OrchardCore.PayLater.Services.PayLaterRenewalBackgroundTask");
        services.AddScoped<ICheckoutHandler, PayLaterTransactionCheckoutHandler>();
        services.AddDisplayDriver<CheckoutFlowPaymentMethod, PayLaterCheckoutPaymentMethodDisplayDriver>();

        services.AddTransactionSource(PayLaterCheckoutPaymentProvider.ProcessorKey, source =>
        {
            source.DisplayName = LocalizationSource.Create<Startup>("Pay later");
            source.Description = LocalizationSource.Create<Startup>("Outstanding balances committed through the offline Pay Later option.");
        });

        services.AddTransactionSource(BankTransferCheckoutPaymentProvider.ProcessorKey, source =>
        {
            source.DisplayName = LocalizationSource.Create<Startup>("Bank transfer");
            source.Description = LocalizationSource.Create<Startup>("Orders the buyer pays by transferring the money from their bank.");
        });

        services.AddTransactionSource(CashOnDeliveryCheckoutPaymentProvider.ProcessorKey, source =>
        {
            source.DisplayName = LocalizationSource.Create<Startup>("Cash on delivery");
            source.Description = LocalizationSource.Create<Startup>("Orders the buyer pays when they are delivered.");
        });

        services
            .AddSiteDisplayDriver<PayLaterSettingsDisplayDriver>()
            .AddSiteDisplayDriver<BankTransferSettingsDisplayDriver>()
            .AddSiteDisplayDriver<CashOnDeliverySettingsDisplayDriver>()
            .AddNavigationProvider<PayLaterAdminMenu>();

        // The Pay Later settings group is guarded by the transaction settings permission, so a role that holds
        // only that permission must be allowed to open the group's settings page.
        services.AddSiteSettingsPermission(PayLaterConstants.SettingsGroupId, TransactionsPermissions.ManageTransactionSettings);
    }
}

/// <summary>
/// How to pay an order placed with an offline method, on its pages, when Orders is enabled.
/// </summary>
[RequireFeatures(OrderConstants.Features.Orders)]
public sealed class OrdersStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDisplayDriver<Order, OrderOfflinePaymentDisplayDriver>();
}
