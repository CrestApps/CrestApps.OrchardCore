using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.DataConnectors.Jobs;

/// <summary>
/// Refreshes, every minute, the imported data sets whose schedule is due or that someone asked to refresh.
/// </summary>
/// <remarks>
/// The job's lock keeps one instance of the site refreshing at a time, and each refresh also locks its data set, so a
/// refresh started from the admin and a scheduled one never overlap.
/// </remarks>
public sealed class DataSetRefreshJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "DataSetRefresh";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromHours(1);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<DataSetRefreshJob>("Connected data set refresh");
        job.Description = LocalizationSource.Create<DataSetRefreshJob>("Refreshes the imported data sets whose schedule is due, or that someone asked to refresh.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);

        return RefreshDueAsync(serviceProvider, run, cancellationToken);
    }

    private static async Task RefreshDueAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        // Absent when the feature's services aren't in this tenant's container, which isn't an error.
        var refreshService = serviceProvider.GetService<IDataSetRefreshService>();

        if (refreshService is null)
        {
            run.Skip();

            return;
        }

        var count = await refreshService.RefreshDueAsync(cancellationToken);

        if (count == 0)
        {
            run.Skip();

            return;
        }

        // Succeeded and failed refreshes alike; crestapps.dataconnector.refresh.duration tells them apart.
        run.AddItems(count);

        var logger = serviceProvider.GetRequiredService<ILogger<DataSetRefreshJob>>();

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Refreshed {Count} imported data set(s).", count);
        }
    }
}
