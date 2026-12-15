using System.Diagnostics;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using YesSql;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Runs the queued AI test runs, a few per pass, each saved as soon as it finishes.
/// </summary>
[BackgroundTask(
    Title = "AI Test Runs",
    Schedule = "* * * * *",
    Description = "Runs the queued AI simulation tests.",
    LockTimeout = 3_000,
    LockExpiration = 600_000)]
public sealed class AITestRunBackgroundTask : IBackgroundTask
{
    /// <summary>
    /// The most runs one pass takes on.
    /// </summary>
    internal const int RunsPerPass = 10;

    private static readonly TimeSpan _passBudget = TimeSpan.FromMinutes(8);

    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(pass => DoWorkCoreAsync(pass, serviceProvider, cancellationToken));

    private static async Task DoWorkCoreAsync(MeasuredTaskRun pass, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var runStore = serviceProvider.GetRequiredService<IAITestRunStore>();
        var runner = serviceProvider.GetRequiredService<AITestRunner>();
        var session = serviceProvider.GetRequiredService<ISession>();
        var logger = serviceProvider.GetRequiredService<ILogger<AITestRunBackgroundTask>>();
        var elapsed = Stopwatch.StartNew();

        var queued = await runStore.ListQueuedAsync(RunsPerPass, cancellationToken);

        if (queued.Count == 0)
        {
            pass.Skip();

            return;
        }

        foreach (var queuedRun in queued)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (elapsed.Elapsed > _passBudget)
            {
                // The rest wait for the next pass.
                pass.BudgetExceeded();

                break;
            }

            try
            {
                // YesSql stops tracking a document once the session commits, and saving an untracked instance adds a
                // second document with the same identifier. So each step loads the run again: the one listed above was
                // loaded before an earlier run in this pass committed.
                var run = await runStore.FindByIdAsync(queuedRun.ItemId, cancellationToken);

                if (run is null || run.Status != AITestRunStatus.Queued)
                {
                    // Deleted, or taken by another node, since it was listed.
                    continue;
                }

                // Marked first and saved, so the list shows it running and a second node never takes it.
                run.Status = AITestRunStatus.Running;
                await runStore.UpdateAsync(run, cancellationToken);
                await session.SaveChangesAsync(cancellationToken);

                // The save above ended the tracking of the run, so the finished state would be saved as a new document.
                run = await runStore.FindByIdAsync(queuedRun.ItemId, cancellationToken);

                await runner.RunAsync(run, cancellationToken);
                await session.SaveChangesAsync(cancellationToken);

                pass.AddItems(1, "ran");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "AI test run '{RunId}' failed in the background.", queuedRun.ItemId.SanitizeLogValue());

                pass.AddItems(1, "failed");
                pass.ReportError(ex);
            }
        }
    }
}
