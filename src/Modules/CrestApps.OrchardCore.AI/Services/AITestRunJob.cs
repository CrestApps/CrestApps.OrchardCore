using System.Diagnostics;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using YesSql;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Runs the queued AI test runs, a few per pass, each saved as soon as it finishes.
/// </summary>
public sealed class AITestRunJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AITestRun";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// The most runs one pass takes on.
    /// </summary>
    internal const int RunsPerPass = 10;

    private static readonly TimeSpan _passBudget = TimeSpan.FromMinutes(8);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AITestRunJob>("AI test runs");
        job.Description = LocalizationSource.Create<AITestRunJob>("Runs the queued AI simulation tests.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => DoWorkCoreAsync(run, serviceProvider, cancellationToken);

    private static async Task DoWorkCoreAsync(MeasuredTaskRun pass, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var runStore = serviceProvider.GetRequiredService<IAITestRunStore>();
        var runner = serviceProvider.GetRequiredService<AITestRunner>();
        var session = serviceProvider.GetRequiredService<ISession>();
        var logger = serviceProvider.GetRequiredService<ILogger<AITestRunJob>>();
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
