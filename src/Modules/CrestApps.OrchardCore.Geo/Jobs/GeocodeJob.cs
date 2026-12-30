using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Geo.Services;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Geo.Jobs;

/// <summary>
/// Geocodes the addresses that are due.
/// </summary>
public sealed class GeocodeJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "Geocode";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <inheritdoc/>
    protected override string LockName => GeoConstants.GeocodeJobLock;

    /// <inheritdoc/>
    protected override TimeSpan LockTimeout => TimeSpan.FromMinutes(20);

    private const int BatchSize = 50;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<GeocodeJob>("Geocode addresses");
        job.Description = LocalizationSource.Create<GeocodeJob>("Finds the coordinates of addresses saved since the last run, and retries those that failed.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var processed = await serviceProvider.GetRequiredService<IGeocodeQueue>().ProcessDueAsync(BatchSize, cancellationToken);

        run.AddItems(processed);

        if (processed >= BatchSize)
        {
            // A full batch means more requests are due than one run takes: the queue is backing up.
            run.BudgetExceeded();
        }
    }
}
