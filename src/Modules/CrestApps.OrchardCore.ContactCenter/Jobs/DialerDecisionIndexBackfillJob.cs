using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Documents;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Indexes, once, the routing decisions and dial suppressions written before the dialer decision log existed, so the
/// decision log report covers them too.
/// </summary>
/// <remarks>
/// It runs here rather than in the migration that creates the log's tables, because saving every past decision during
/// activation would hold up a tenant with a long event history. Each run indexes a bounded number of pages and
/// remembers where it stopped, so it resumes after a restart and stops for good once it has reached the end.
/// </remarks>
public sealed class DialerDecisionIndexBackfillJob : OneTimeJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "DialerDecisionIndexBackfill";

    private const int PagesPerRun = 25;

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <inheritdoc/>
    protected override string JobName => Name;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<DialerDecisionIndexBackfillJob>("Contact center dialer decision index backfill");
        job.Description = LocalizationSource.Create<DialerDecisionIndexBackfillJob>("Indexes the routing decisions and dial suppressions recorded before the dialer decision log existed.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task<bool> ExecuteBatchAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var state = await serviceProvider.GetRequiredService<IDocumentManager<ContactCenterBackfillState>>().GetOrCreateImmutableAsync();
        var progress = new Dictionary<string, DialerDecisionIndexBackfill.Result>(StringComparer.Ordinal);
        var store = serviceProvider.GetRequiredService<IStore>();
        var logger = serviceProvider.GetRequiredService<ILogger<DialerDecisionIndexBackfillJob>>();
        var finished = true;
        var indexed = 0;

        try
        {
            foreach (var source in DialerDecisionIndexBackfill.Sources)
            {
                if (state.Completed.Contains(source.Name))
                {
                    continue;
                }

                var result = await DialerDecisionIndexBackfill.RunAsync(
                    store,
                    source,
                    state.Cursors.GetValueOrDefault(source.Name),
                    PagesPerRun,
                    cancellationToken);

                indexed += result.Indexed;

                progress[source.Name] = result;
                finished &= result.Finished;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            run.ReportError(ex);
            // A decision missing from a report is not a reason to disturb the tenant; the next run picks up from the
            // last page that was saved.
            logger.LogWarning(ex, "Could not index the dialer decisions recorded before the dialer decision log existed.");
            finished = false;
        }

        if (indexed > 0 && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Indexed {DecisionCount} dialer decisions recorded before the dialer decision log existed.",
                indexed);
        }

        run.AddItems(indexed, "indexed");

        if (progress.Count > 0)
        {
            await serviceProvider.UpdateBackfillStateAsync<ContactCenterBackfillState>(saved =>
            {
                foreach (var (source, result) in progress)
                {
                    if (result.Finished)
                    {
                        saved.Completed.Add(source);
                        saved.Cursors.Remove(source);
                    }
                    else
                    {
                        saved.Cursors[source] = result.Cursor;
                    }
                }
            });
        }

        return finished;
    }
}
