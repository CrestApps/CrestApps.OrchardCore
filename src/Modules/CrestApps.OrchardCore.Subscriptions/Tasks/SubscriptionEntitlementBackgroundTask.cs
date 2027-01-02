using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Subscriptions.Tasks;

/// <summary>
/// Tries again what an agreement could not be granted, or what could not be taken back from one that ended.
/// </summary>
[BackgroundTask(
    Title = "Subscription entitlements",
    Schedule = "*/5 * * * *",
    Description = "Tries again to grant what subscriptions entitle to, or to take it back, after it failed.",
    LockTimeout = 1_000,
    LockExpiration = 300_000)]
public sealed class SubscriptionEntitlementBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var (done, failed) = await serviceProvider.GetRequiredService<LeasedWorkRunner<SubscriptionEntitlementWork>>().RunDueAsync(cancellationToken);

            run.AddItems(done, "done");
            run.AddItems(failed, "failed");

            if (done + failed == 0)
            {
                run.Skip();
            }
        });
}
