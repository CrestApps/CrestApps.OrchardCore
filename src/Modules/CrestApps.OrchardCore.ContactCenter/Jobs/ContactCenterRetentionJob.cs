using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Drains every Contact Center table of records beyond its configured data-governance retention window once a
/// day.
/// </summary>
public sealed class ContactCenterRetentionJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ContactCenterRetention";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ContactCenterRetentionJob>("Contact center data retention");
        job.Description = LocalizationSource.Create<ContactCenterRetentionJob>("Purges contact center records older than their configured retention windows.");
        job.Schedule = "0 3 * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var retentionService = serviceProvider.GetRequiredService<IContactCenterRetentionService>();
        var logger = serviceProvider.GetRequiredService<ILogger<ContactCenterRetentionJob>>();

        try
        {
            var report = await retentionService.PurgeAsync(cancellationToken);

            run.AddItems(report.TotalPurged, "purged");

            if (report.WorkRemains)
            {
                run.BudgetExceeded();

                // Without this the cycle would look successful while the database kept growing, which is the
                // failure mode a silently truncating batch cap produces.
                var starvedEntities = string.Join(
                    ", ",
                    report.Entities.Where(entity => entity.WorkRemains).Select(entity => entity.EntityName));

                logger.LogWarning(
                    "Contact Center retention purged {PurgedCount} records but did not reach steady state for: {StarvedEntities}. Raise 'CrestApps:ContactCenter:Retention:MaxPurgeBatchesPerCycle' or shorten the retention windows.",
                    report.TotalPurged,
                    starvedEntities);
            }
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while purging expired Contact Center records.");
        }
    }
}
