using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.AccountingSync.BackgroundTasks;

[BackgroundTask(
    Title = "Release prepaid revenue",
    Schedule = "30 3 * * *",
    Description = "Queues, for the accounting package, the release from deferred revenue of the prepaid work used and expired in each ended period of a prepaid agreement.",
    LockTimeout = 1_000,
    LockExpiration = 900_000)]
public sealed class AccountingPrepaidUsageBackgroundTask : IBackgroundTask
{
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var queued = await serviceProvider.GetRequiredService<IAccountingSyncService>().ExportPrepaidUsageAsync(cancellationToken);

            run.AddItems(queued, "queued");

            if (queued == 0)
            {
                run.Skip();
            }
        });
}
