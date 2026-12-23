using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.FollowUps;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Every minute: tells the observers that could not be told of a change when it was saved.
/// </summary>
[BackgroundTask(
    Title = "Payment authorization follow-ups",
    Schedule = "* * * * *",
    Description = "Sends copies and tells the modules concerned that an authorization was granted, revoked or ended, when that failed at the time.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
internal sealed class PaymentAuthorizationFollowUpBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var (done, failed) = await serviceProvider.GetRequiredService<LeasedWorkRunner<PaymentAuthorizationWork>>().RunDueAsync(cancellationToken);

            run.AddItems(done, "done");
            run.AddItems(failed, "failed");

            if (done + failed == 0)
            {
                run.Skip();
            }
        });
}
