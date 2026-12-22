using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Workflows.Models;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using YesSql;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Scores each enabled QA cohort's sample of the conversations that closed since its last pass, and raises the
/// <c>AI Conversation Evaluated</c> event for each score.
/// </summary>
[BackgroundTask(
    Title = "AI QA cohorts",
    Schedule = "*/10 * * * *",
    Description = "Scores a sample of closed AI conversations for each QA cohort.",
    LockTimeout = 3_000,
    LockExpiration = 900_000)]
public sealed class AIQACohortBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(run => DoWorkCoreAsync(run, serviceProvider, cancellationToken));

    private static async Task DoWorkCoreAsync(MeasuredTaskRun run, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var store = serviceProvider.GetRequiredService<IAIQACohortStore>();
        var evaluator = serviceProvider.GetRequiredService<AIQACohortEvaluator>();
        var session = serviceProvider.GetRequiredService<ISession>();
        var logger = serviceProvider.GetRequiredService<ILogger<AIQACohortBackgroundTask>>();

        foreach (var listed in await store.ListEnabledAsync(cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                // YesSql stops tracking every document once the session commits, and saving an untracked instance adds
                // a second document with the same identifier. The cohort listed above was loaded before the previous
                // cohort committed, so it is loaded again here.
                var cohort = await store.FindByIdAsync(listed.ItemId, cancellationToken);

                if (cohort is null)
                {
                    continue;
                }

                var evaluations = await evaluator.EvaluateNextAsync(cohort, cancellationToken);

                await session.SaveChangesAsync(cancellationToken);
                await SaveProgressAsync(store, session, cohort, logger, cancellationToken);

                foreach (var evaluation in evaluations)
                {
                    await AIConversationEvaluatedEvent.TriggerAsync(serviceProvider, evaluation, logger);
                }

                run.AddItems(evaluations.Count, "evaluated");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "QA cohort '{CohortId}' could not be scored.", listed.ItemId.SanitizeLogValue());

                run.AddItems(1, "cohort_failed");
                run.ReportError(ex);
            }
        }

        if (run.Items.Count == 0)
        {
            // No cohort had a closed conversation to score.
            run.Skip();
        }
    }

    // A pass asks a model about each conversation, so it can take minutes, and an administrator may have changed, disabled
    // or deleted the cohort meanwhile. Only how far the pass came is saved, on the cohort as it is stored now.
    private static async Task SaveProgressAsync(IAIQACohortStore store, ISession session, AIQACohort scored, ILogger logger, CancellationToken cancellationToken)
    {
        // The evaluations were just committed, so this reads the cohort again instead of returning the one the pass changed.
        var cohort = await store.FindByIdAsync(scored.ItemId, cancellationToken);

        if (cohort is null)
        {
            return;
        }

        cohort.CursorUtc = scored.CursorUtc;
        cohort.Progress = scored.Progress;

        try
        {
            await store.SaveProgressAsync(cohort, cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            // It was changed in this very moment. The next pass starts where this one did, and skips what was scored.
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("QA cohort '{CohortId}' was changed while its progress was saved, so its next pass starts from the same conversation.", scored.ItemId.SanitizeLogValue());
            }
        }
    }
}
