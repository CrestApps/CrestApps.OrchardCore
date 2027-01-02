using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Subscriptions.Tasks;

/// <summary>
/// Finishes changes of plan that waited for the end of the paid period, and those the payment provider gave no answer about.
/// </summary>
[BackgroundTask(
    Title = "Subscription plan changes",
    Schedule = "*/5 * * * *",
    Description = "Puts subscriptions on their new plan when their paid period ends, and asks the payment provider again about a change it gave no answer about.",
    LockTimeout = 1_000,
    LockExpiration = 300_000)]
public sealed class SubscriptionPlanChangeBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var (done, failed) = await serviceProvider.GetRequiredService<LeasedWorkRunner<SubscriptionPlanChangeWork>>().RunDueAsync(cancellationToken);

            run.AddItems(done, "done");
            run.AddItems(failed, "failed");

            if (done + failed == 0)
            {
                run.Skip();
            }
        });
}
