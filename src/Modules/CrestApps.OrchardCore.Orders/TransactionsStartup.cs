using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Jobs;
using CrestApps.OrchardCore.Transactions;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders;

/// <summary>
/// Delivers the orders paid later whose delivery was missed. What they owe is kept by the Transactions feature, which Orders
/// works without.
/// </summary>
[RequireFeatures(TransactionsConstants.Features.Area)]
public sealed class TransactionsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // An order is looked at again after a payment is committed, and that look is kept in memory until then; the sweep
        // makes up for one a restart lost.
        services.AddScoped<OrderSettlementSweeper>();
        services.AddJob<PaidOrdersJob>(PaidOrdersJob.Name, PaidOrdersJob.Describe)
            .ReplaceBackgroundTask(PaidOrdersJob.Name, "CrestApps.OrchardCore.Orders.BackgroundTasks.PaidOrdersBackgroundTask");
    }
}
