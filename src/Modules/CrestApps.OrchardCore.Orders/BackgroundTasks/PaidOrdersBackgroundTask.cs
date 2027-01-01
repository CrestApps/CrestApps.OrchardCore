using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Orders.BackgroundTasks;

/// <summary>
/// Every 15 minutes, delivers what an order paid later held back when its balances are all paid and the look at it after the
/// last payment was lost, such as when the site restarted at that moment.
/// </summary>
[BackgroundTask(
    Title = "Paid orders not delivered",
    Schedule = "*/15 * * * *",
    Description = "Delivers what an order paid later held back, when it was paid and its delivery was missed.",
    LockTimeout = 3_000,
    LockExpiration = 600_000)]
public sealed class PaidOrdersBackgroundTask : IBackgroundTask
{
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        return this.RunAsync(async run =>
        {
            var released = await serviceProvider.GetRequiredService<OrderSettlementSweeper>().SweepAsync(cancellationToken);

            run.AddItems(released, "released");
        });
    }
}
