using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Posts the approved periods whose posting failed (workflow W7: a partial failure leaves the time approved and unposted,
/// and it is tried again), a few at a time, every ten minutes.
/// </summary>
[BackgroundTask(
    Title = "Time approval posting",
    Schedule = "*/10 * * * *",
    Description = "Posts approved time whose posting failed: rate snapshots and billable items.",
    LockTimeout = 3_000,
    LockExpiration = 600_000)]
public sealed class TimeApprovalPostingBackgroundTask : IBackgroundTask
{
    // How many periods a run posts at most.
    private const int BatchSize = 50;

    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var store = serviceProvider.GetRequiredService<TimeApprovalStore>();
            var logger = serviceProvider.GetRequiredService<ILogger<TimeApprovalPostingBackgroundTask>>();
            var posting = serviceProvider.GetServices<ITimeEntryPostingService>().ToList();

            if (posting.Count == 0)
            {
                run.Skip();

                return;
            }

            foreach (var approval in await store.ListUnpostedAsync(BatchSize, cancellationToken))
            {
                foreach (var service in posting)
                {
                    try
                    {
                        var result = await service.PostAsync(approval.ItemId, cancellationToken);

                        run.AddItems(1, result.Succeeded ? "posted" : "failed");
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        logger.LogError(exception, "The approved time '{ApprovalId}' could not be posted.", approval.ItemId);
                        run.AddItems(1, "failed");
                    }
                }
            }
        });
}
