using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Workflows.Models;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using YesSql;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Scores each enabled QA cohort's sample of the conversations that closed since its last pass, and raises the
/// <c>AI Conversation Evaluated</c> event for each score.
/// </summary>
public sealed class AIQACohortJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AIQACohort";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AIQACohortJob>("AI QA cohorts");
        job.Description = LocalizationSource.Create<AIQACohortJob>("Scores a sample of closed AI conversations for each QA cohort.");
        job.Schedule = "*/10 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => DoWorkCoreAsync(run, serviceProvider, cancellationToken);

    private static async Task DoWorkCoreAsync(MeasuredTaskRun run, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var store = serviceProvider.GetRequiredService<IAIQACohortStore>();
        var logger = serviceProvider.GetRequiredService<ILogger<AIQACohortJob>>();

        foreach (var listed in await store.ListEnabledAsync(cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            var evaluations = new List<AIConversationEvaluation>();

            try
            {
                // Each cohort has its own session. YesSql cancels a session whose save failed: it stores nothing more and
                // doesn't say so, and the cohorts after it would be scored for nothing.
                await ShellScope.UsingChildScopeAsync(async scope =>
                {
                    var cohorts = scope.ServiceProvider.GetRequiredService<IAIQACohortStore>();
                    var session = scope.ServiceProvider.GetRequiredService<ISession>();
                    var cohort = await cohorts.FindByIdAsync(listed.ItemId, cancellationToken);

                    if (cohort is null)
                    {
                        return;
                    }

                    await scope.ServiceProvider.GetRequiredService<AIQACohortEvaluator>().EvaluateNextAsync(cohort, evaluations, cancellationToken);
                    await session.SaveChangesAsync(cancellationToken);
                    await SaveProgressAsync(cohorts, session, cohort, logger, cancellationToken);
                });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "QA cohort '{CohortId}' could not be scored.", listed.ItemId.SanitizeLogValue());

                run.AddItems(1, "cohort_failed");
                run.ReportError(ex);
            }
            finally
            {
                // Also when the pass failed later or the site stops: these are stored, so no later run raises their events.
                run.AddItems(evaluations.Count, "evaluated");

                foreach (var evaluation in evaluations)
                {
                    await TriggerAsync(run, evaluation, logger);
                }
            }
        }

        if (run.Items.Count == 0)
        {
            // No cohort had a closed conversation to score.
            run.Skip();
        }
    }

    // The workflows of an evaluation run in a session of their own, so one that fails to save takes nothing else with it.
    private static async Task TriggerAsync(MeasuredTaskRun run, AIConversationEvaluation evaluation, ILogger logger)
    {
        try
        {
            await ShellScope.UsingChildScopeAsync(scope => AIConversationEvaluatedEvent.TriggerAsync(scope.ServiceProvider, evaluation, logger));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "What the workflows of evaluation '{EvaluationId}' changed could not be saved.", evaluation.ItemId.SanitizeLogValue());
            run.ReportError(ex);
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
