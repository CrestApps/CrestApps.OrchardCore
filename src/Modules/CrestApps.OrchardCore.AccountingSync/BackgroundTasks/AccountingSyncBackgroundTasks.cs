using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.AccountingSync.BackgroundTasks;

[BackgroundTask(
    Title = "Send the accounting sync",
    Schedule = "*/5 * * * *",
    Description = "Queues issued invoices, credit notes and voids the accounting sync has not queued yet, sends the entries that are due to the accounting package, and tries again the ones that failed for a reason that may pass.",
    LockTimeout = 1_000,
    LockExpiration = 600_000)]
public sealed class AccountingSyncBackgroundTask : IBackgroundTask
{
    public const int MaxBatchesPerRun = 10;

    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var queued = await serviceProvider.GetRequiredService<IAccountingSyncService>().QueueMissedDocumentsAsync(cancellationToken);
            var runner = serviceProvider.GetRequiredService<LeasedWorkRunner<AccountingSyncEntry>>();
            var sent = 0;
            var notSent = 0;

            for (var batch = 0; batch < MaxBatchesPerRun; batch++)
            {
                var (done, failed) = await runner.RunDueAsync(cancellationToken);

                sent += done;
                notSent += failed;

                if (done + failed < AccountingSyncWorkHandler.MaxPerRun)
                {
                    break;
                }
            }

            run.AddItems(queued, "queued");
            run.AddItems(sent, "sent");
            run.AddItems(notSent, "failed");

            if (queued == 0 && sent == 0 && notSent == 0)
            {
                run.Skip();
            }
        });
}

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
