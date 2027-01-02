using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.SiteLimits.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.SiteLimits.Services;

/// <summary>
/// Looks at the limits of the site's plan once an hour, and warns when one is near or reached.
/// </summary>
[BackgroundTask(
    Title = "Site limits",
    Schedule = "17 * * * *",
    Description = "Warns administrators once when 80%, 95% and all of a limit of the site's plan is used.",
    LockTimeout = 3_000,
    LockExpiration = 300_000)]
public sealed class SiteUsageBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            // A site without a plan counts nothing.
            if (serviceProvider.GetRequiredService<SitePlanLimits>().GetKinds().Count == 0)
            {
                run.Skip();

                return;
            }

            run.AddItems(await serviceProvider.GetRequiredService<SiteUsageWarner>().RunAsync(cancellationToken));
        });
}
