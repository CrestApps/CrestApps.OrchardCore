using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Psa.Analytics.BackgroundTasks;

/// <summary>
/// Keeps yesterday's KPI snapshot, every night (R14: measured through <see cref="BackgroundTaskTelemetry"/>, no
/// record IDs in its tags).
/// </summary>
[BackgroundTask(
    Title = "PSA KPI Snapshot",
    Schedule = "30 2 * * *",
    Description = "Keeps a snapshot of the PSA KPIs of the month to date every night, for the trends.",
    LockTimeout = 3_000,
    LockExpiration = 600_000)]
public sealed class PsaKpiSnapshotBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var kpis = serviceProvider.GetRequiredService<PsaKpiService>();
            var snapshots = serviceProvider.GetRequiredService<PsaKpiSnapshotService>();
            var yesterday = (await kpis.GetTodayAsync()).AddDays(-1);

            if (await snapshots.ExistsAsync(yesterday, cancellationToken))
            {
                run.AddItems(1, "skipped");

                return;
            }

            if (await snapshots.TakeAsync(yesterday, cancellationToken) is null)
            {
                serviceProvider.GetRequiredService<ILogger<PsaKpiSnapshotBackgroundTask>>()
                    .LogWarning("The PSA KPI snapshot was not kept: the site has no super user to compute it as.");
                run.AddItems(1, "skipped");

                return;
            }

            run.AddItems(1);
        });
}
