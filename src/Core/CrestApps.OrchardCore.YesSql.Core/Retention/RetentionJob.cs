using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Retention;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.YesSql.Core.Retention;

/// <summary>
/// The one retention job: once a day it runs every <see cref="IRetentionPolicy"/> the tenant's features registered.
/// </summary>
public sealed class RetentionJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "DataRetention";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<RetentionJob>("Data retention");
        job.Description = LocalizationSource.Create<RetentionJob>("Removes logs, deliveries, codes and other records older than their retention windows.");
        job.Schedule = "30 3 * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<RetentionJob>>();
        var options = serviceProvider.GetRequiredService<IOptions<RetentionOptions>>().Value;

        try
        {
            var report = await RetentionRunner.RunAsync(
                serviceProvider.GetServices<IRetentionPolicy>(),
                serviceProvider.GetRequiredService<ISession>(),
                serviceProvider.GetRequiredService<IClock>().UtcNow,
                options.PurgeBatchSize > 0 ? options.PurgeBatchSize : RetentionOptions.DefaultPurgeBatchSize,
                options.MaxPurgeBatchesPerCycle > 0 ? options.MaxPurgeBatchesPerCycle : RetentionOptions.DefaultMaxPurgeBatchesPerCycle,
                logger,
                cancellationToken);

            run.AddItems(report.TotalPurged, "purged");

            if (report.WorkRemains)
            {
                run.BudgetExceeded();

                logger.LogWarning(
                    "Retention removed {PurgedCount} records but did not reach steady state for: {Policies}. Raise 'CrestApps:Retention:MaxPurgeBatchesPerCycle' or shorten the retention windows.",
                    report.TotalPurged,
                    string.Join(", ", report.Policies.Where(policy => policy.WorkRemains).Select(policy => policy.Name)));
            }
        }
        catch (Exception ex)
        {
            run.ReportError(ex);
            logger.LogError(ex, "An error occurred while removing expired records.");
        }
    }
}
