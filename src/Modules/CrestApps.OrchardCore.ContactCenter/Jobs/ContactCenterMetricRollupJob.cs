using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Folds appended event count contributions into the daily totals they belong to. Counting is appended rather
/// than accumulated in place so that concurrent writers never contend for one row, which leaves the folding to
/// be done afterwards by a single roller. The job lock is what makes it single-writer across
/// nodes, so the totals are only ever updated from one place at a time.
/// </summary>
public sealed class ContactCenterMetricRollupJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ContactCenterMetricRollup";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ContactCenterMetricRollupJob>("Contact center metric rollup");
        job.Description = LocalizationSource.Create<ContactCenterMetricRollupJob>("Folds appended contact center event counts into their daily totals.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var rollupService = serviceProvider.GetRequiredService<IContactCenterMetricRollupService>();
        var logger = serviceProvider.GetRequiredService<ILogger<ContactCenterMetricRollupJob>>();

        try
        {
            var folded = await rollupService.RollupAsync(cancellationToken);

            run.AddItems(folded, "folded");

            if (folded > 0 && logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("Folded {Count} Contact Center event metric contribution(s) into their daily totals.", folded);
            }
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while folding Contact Center event metric contributions.");
        }
    }
}
