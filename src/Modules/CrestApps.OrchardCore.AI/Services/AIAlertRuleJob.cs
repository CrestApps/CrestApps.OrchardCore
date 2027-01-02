using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.AI.Services;

/// <summary>
/// Checks the AI alert rules that are due and notifies each change.
/// </summary>
public sealed class AIAlertRuleJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AIAlertRule";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AIAlertRuleJob>("AI alert rules");
        job.Description = LocalizationSource.Create<AIAlertRuleJob>("Checks the AI alert rules and notifies when one triggers or resolves.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => DoWorkCoreAsync(run, serviceProvider, cancellationToken);

    private static async Task DoWorkCoreAsync(MeasuredTaskRun run, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var store = serviceProvider.GetRequiredService<IAIAlertRuleStore>();
        var evaluator = serviceProvider.GetRequiredService<AIAlertRuleEvaluator>();
        var notifier = serviceProvider.GetRequiredService<AIAlertRuleNotifier>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var session = serviceProvider.GetRequiredService<ISession>();
        var logger = serviceProvider.GetRequiredService<ILogger<AIAlertRuleJob>>();
        var now = clock.UtcNow;

        foreach (var listed in await store.ListEnabledAsync(cancellationToken))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (!AIAlertRuleEvaluator.IsDue(listed, now))
            {
                continue;
            }

            try
            {
                // YesSql stops tracking every document once the session commits, and saving an untracked instance adds
                // a second document with the same identifier. The rule listed above was loaded before the previous rule
                // committed, so it is loaded again here.
                var rule = await store.FindByIdAsync(listed.ItemId, cancellationToken);

                if (rule is null)
                {
                    continue;
                }

                var change = await evaluator.CheckAsync(rule, now, cancellationToken);

                await store.UpdateAsync(rule, cancellationToken);
                await session.SaveChangesAsync(cancellationToken);
                await notifier.NotifyAsync(rule, change);

                run.AddItems(1, "checked");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "AI alert rule '{RuleId}' could not be checked.", listed.ItemId.SanitizeLogValue());

                run.AddItems(1, "failed");
                run.ReportError(ex);
            }
        }

        if (run.Items.Count == 0)
        {
            // No rule was due.
            run.Skip();
        }
    }
}
