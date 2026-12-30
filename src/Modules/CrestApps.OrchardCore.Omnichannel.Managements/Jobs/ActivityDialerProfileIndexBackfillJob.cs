using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Documents;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Jobs;

/// <summary>
/// Indexes the dialer profile of the open dialer activities saved before the activity index carried it, so Manage
/// Activities can filter them by dialer profile.
/// </summary>
/// <remarks>
/// An activity is indexed again whenever it is saved, so only the open records nothing has touched since need this.
/// It runs here rather than in the migration that adds the column, because re-saving every open dialer record during
/// activation would hold up the tenant on a large list.
/// </remarks>
public sealed class ActivityDialerProfileIndexBackfillJob : OneTimeJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ActivityDialerProfileIndexBackfill";

    internal const string BackfillName = "ActivityDialerProfileId";

    private const int PageSize = 200;
    private const int PagesPerRun = 25;

    private static readonly string[] _dialerSources =
    [
        ActivitySources.Dialer,
        ActivitySources.PreviewDial,
        ActivitySources.PowerDial,
        ActivitySources.ProgressiveDial,
        ActivitySources.PredictiveDial,
        ActivitySources.Callback,
    ];

    private static readonly ActivityStatus[] _openStatuses =
    [
        ActivityStatus.NotStated,
        ActivityStatus.Scheduled,
        ActivityStatus.Pending,
        ActivityStatus.AwaitingAgentResponse,
        ActivityStatus.Failed,
        ActivityStatus.Cancelled,
    ];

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
        job.Title = LocalizationSource.Create<ActivityDialerProfileIndexBackfillJob>("Omnichannel activity dialer profile backfill");
        job.Description = LocalizationSource.Create<ActivityDialerProfileIndexBackfillJob>("Indexes the dialer profile of open dialer activities saved before the index carried it.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task<bool> ExecuteBatchAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var state = await serviceProvider.GetRequiredService<IDocumentManager<OmnichannelBackfillState>>().GetOrCreateImmutableAsync();

        if (state.Completed.Contains(BackfillName))
        {
            return true;
        }

        var store = serviceProvider.GetRequiredService<IStore>();
        var cursor = state.Cursors.GetValueOrDefault(BackfillName);
        var reindexed = 0;
        var finished = false;

        for (var page = 0; page < PagesPerRun && !finished; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await using var session = store.CreateSession();

            var activities = (await session.Query<OmnichannelActivity, OmnichannelActivityIndex>(index =>
                    index.DialerProfileId == null &&
                    index.Source.IsIn(_dialerSources) &&
                    index.Status.IsIn(_openStatuses) &&
                    index.DocumentId > cursor,
                    collection: OmnichannelConstants.CollectionName)
                .OrderBy(index => index.DocumentId)
                .Take(PageSize)
                .ListAsync(cancellationToken))
                .ToList();

            if (activities.Count == 0)
            {
                finished = true;

                break;
            }

            var pageCursor = cursor;
            var pageReindexed = 0;

            foreach (var activity in activities)
            {
                pageCursor = Math.Max(pageCursor, activity.Id);

                // Saving the activity unchanged writes its index row again, now with the dialer profile it records.
                if (!string.IsNullOrEmpty(activity.DialerProfileId))
                {
                    // Checked, so a change that routing or another job made to the activity meanwhile is never undone.
                    await session.SaveAsync(activity, checkConcurrency: true, collection: OmnichannelConstants.CollectionName, cancellationToken: cancellationToken);
                    pageReindexed++;
                }
            }

            try
            {
                await session.SaveChangesAsync(cancellationToken);
            }
            catch (ConcurrencyException)
            {
                // Nothing of the page was saved. The next run reads it again, without the activities saved meanwhile.
                break;
            }

            cursor = pageCursor;
            reindexed += pageReindexed;
        }

        run.AddItems(reindexed, "reindexed");
        if (reindexed > 0)
        {
            var logger = serviceProvider.GetRequiredService<ILogger<ActivityDialerProfileIndexBackfillJob>>();

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Indexed the dialer profile of {ActivityCount} open dialer activities saved before the index carried it.", reindexed);
            }
        }

        if (!finished)
        {
            // The run read its pages and stopped; the activities after its cursor wait for the next run.
            run.BudgetExceeded();
        }

        await serviceProvider.UpdateBackfillStateAsync<OmnichannelBackfillState>(saved =>
        {
            if (finished)
            {
                saved.Completed.Add(BackfillName);
                saved.Cursors.Remove(BackfillName);
            }
            else
            {
                saved.Cursors[BackfillName] = cursor;
            }
        });

        return finished;
    }
}
