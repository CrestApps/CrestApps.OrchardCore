using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Subscriptions.Core.Handlers;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions;

/// <summary>
/// Registers what a subscription does with its own transactions. Every subscription handler is created whenever a
/// subscription is loaded through its manager, so one that needs the ledger is registered only when Transactions is on.
/// </summary>
[RequireFeatures(CheckoutConstants.Features.Area, TransactionsConstants.Features.Area)]
public sealed class TransactionsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // A subscription that ends before its first payment has its unpaid first transaction canceled, so nobody pays for nothing.
        services.AddScoped<ISubscriptionLifecycleHandler, SubscriptionFirstCycleCancellationHandler>();

        // One restored after it expired is invoiced again from that day: the renewal sweep had stopped its schedule for good.
        services.AddScoped<ISubscriptionLifecycleHandler, SubscriptionRestoredScheduleHandler>();

        // A change of plan of a subscription this site invoices itself.
        services.AddScoped<SubscriptionPlanLedger>();
    }
}
