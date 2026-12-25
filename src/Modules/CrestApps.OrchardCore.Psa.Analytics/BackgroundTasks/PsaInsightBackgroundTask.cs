using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Psa.Analytics.Insights;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.Psa.Analytics.BackgroundTasks;

/// <summary>
/// Finds the insight cards every night, up to yesterday, after the KPI snapshot (measured through
/// <see cref="BackgroundTaskTelemetry"/>, no record IDs in its tags). The cards are stored, so a page never computes
/// them.
/// </summary>
[BackgroundTask(
    Title = "PSA Insight Cards",
    Schedule = "45 2 * * *",
    Description = "Finds spikes in ticket volume and agreements at risk every night, as cards for people to review.",
    LockTimeout = 3_000,
    LockExpiration = 600_000)]
public sealed class PsaInsightBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var yesterday = (await serviceProvider.GetRequiredService<PsaKpiService>().GetTodayAsync()).AddDays(-1);
            var open = await serviceProvider.GetRequiredService<PsaInsightService>().RunAsync(yesterday, cancellationToken);

            if (open is null)
            {
                run.AddItems(1, "skipped");

                return;
            }

            run.AddItems(open.Value);
        });
}
