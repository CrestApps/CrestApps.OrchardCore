using CrestApps.OrchardCore.Consent.Core.Models;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Consent.Services;

/// <summary>
/// Tells the modules concerned that a person opted out or back in, and tells one that failed again.
/// </summary>
[BackgroundTask(
    Title = "Consent changes",
    Schedule = "*/5 * * * *",
    Description = "Tells the modules concerned that a person opted out or back in, so that they take back what they planned.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
internal sealed class ConsentChangeBackgroundTask : IBackgroundTask
{
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var (done, failed) = await serviceProvider.GetRequiredService<LeasedWorkRunner<ConsentChangeWork>>().RunDueAsync(cancellationToken);

            run.AddItems(done, "done");
            run.AddItems(failed, "failed");

            if (done + failed == 0)
            {
                run.Skip();
            }
        });
}
