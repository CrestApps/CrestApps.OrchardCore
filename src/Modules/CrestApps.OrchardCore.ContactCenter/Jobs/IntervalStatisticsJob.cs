using CrestApps.OrchardCore.ContactCenter.IntervalStatistics;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using YesSql;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Keeps the 15-minute interval statistics of queues and agents up to date, a few days per run. The job
/// lock is what makes the roller single-writer across nodes.
/// </summary>
public sealed class IntervalStatisticsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "IntervalStatistics";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<IntervalStatisticsJob>("Contact center interval statistics");
        job.Description = LocalizationSource.Create<IntervalStatisticsJob>("Computes the 15-minute statistics of every queue and agent for today, backfills earlier days, and runs a rebuild an administrator asked for.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var roller = serviceProvider.GetRequiredService<IntervalStatisticsRoller>();
        var logger = serviceProvider.GetRequiredService<ILogger<IntervalStatisticsJob>>();

        try
        {
            await roller.RollAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            // A rebuild was asked for during the run. The next run starts from it.
            logger.LogInformation("The Contact Center interval statistics changed during a run; the next run continues.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while updating the Contact Center interval statistics.");
        }
    }
}
