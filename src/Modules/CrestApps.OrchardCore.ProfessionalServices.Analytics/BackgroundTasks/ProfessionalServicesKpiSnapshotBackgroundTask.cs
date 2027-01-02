using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.BackgroundTasks;

/// <summary>
/// Keeps yesterday's KPI snapshot, every night (R14: measured through <see cref="BackgroundTaskTelemetry"/>, no
/// record IDs in its tags).
/// </summary>
[BackgroundTask(
    Title = "Professional Services KPI Snapshot",
    Schedule = "30 2 * * *",
    Description = "Keeps a snapshot of the professional services KPIs of the month to date every night, for the trends.",
    LockTimeout = 3_000,
    LockExpiration = 600_000)]
public sealed class ProfessionalServicesKpiSnapshotBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var kpis = serviceProvider.GetRequiredService<ProfessionalServicesKpiService>();
            var snapshots = serviceProvider.GetRequiredService<ProfessionalServicesKpiSnapshotService>();
            var yesterday = (await kpis.GetTodayAsync()).AddDays(-1);

            if (await snapshots.ExistsAsync(yesterday, cancellationToken))
            {
                run.AddItems(1, "skipped");

                return;
            }

            if (await snapshots.TakeAsync(yesterday, cancellationToken) is null)
            {
                serviceProvider.GetRequiredService<ILogger<ProfessionalServicesKpiSnapshotBackgroundTask>>()
                    .LogWarning("The professional services KPI snapshot was not kept: the site has no super user to compute it as.");
                run.AddItems(1, "skipped");

                return;
            }

            run.AddItems(1);
        });
}
