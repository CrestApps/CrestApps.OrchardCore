using System.Diagnostics;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deliverability;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Jobs;

/// <summary>
/// Deletes delivery log entries older than any window sending limits and health are counted over, so the log stays the
/// size of a month's mail. The suppression list is never pruned.
/// </summary>
/// <remarks>
/// A busy address logs tens of thousands of entries a day, so the job runs every ten minutes and deletes batch after
/// batch until nothing is left to delete or its time is up, rather than a fixed number an hour that falls behind.
/// </remarks>
public sealed class EmailDeliveryLogPruningJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "EmailDeliveryLogPruning";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    private const int BatchSize = 500;

    // A run stops after this long even with entries left, well inside the ten minutes its lock lasts and before the next
    // run; that run carries on where this one stopped.
    private static readonly TimeSpan _timeBudget = TimeSpan.FromMinutes(4);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<EmailDeliveryLogPruningJob>("Email delivery log pruning");
        job.Description = LocalizationSource.Create<EmailDeliveryLogPruningJob>("Deletes email delivery log entries older than 30 days.");
        job.Schedule = "*/10 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var log = serviceProvider.GetRequiredService<IEmailDeliveryLog>();
        var session = serviceProvider.GetRequiredService<ISession>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var cutoff = clock.UtcNow.Subtract(EmailHealthPolicy.DeliveryLogRetention);
        var started = Stopwatch.GetTimestamp();
        var deleted = 0;

        while (!cancellationToken.IsCancellationRequested && Stopwatch.GetElapsedTime(started) < _timeBudget)
        {
            var count = await log.PruneAsync(cutoff, BatchSize, cancellationToken);

            if (count == 0)
            {
                break;
            }

            // Each batch is committed on its own, so a long run holds no lock on the log for longer than one batch.
            await session.SaveChangesAsync(cancellationToken);
            deleted += count;

            if (count < BatchSize)
            {
                break;
            }
        }

        if (deleted > 0)
        {
            var logger = serviceProvider.GetRequiredService<ILogger<EmailDeliveryLogPruningJob>>();

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Deleted {Count} email delivery log entries older than {Days} days.", deleted, (int)EmailHealthPolicy.DeliveryLogRetention.TotalDays);
            }
        }
    }
}
