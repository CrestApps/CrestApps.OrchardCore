using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.BackgroundTasks;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Assets.BackgroundTasks;

/// <summary>
/// Asks each discovery source for its devices and keeps their assets up to date, by external key.
/// </summary>
[BackgroundTask(
    Title = "Asset discovery",
    Schedule = "0 * * * *",
    Description = "Asks each discovery source, such as a remote monitoring tool, for its devices and creates or updates their assets by external key, keeping the values people set by hand.",
    LockTimeout = 1_000,
    LockExpiration = 3_600_000)]
public sealed class AssetDiscoveryBackgroundTask : IBackgroundTask
{
    /// <inheritdoc/>
    public Task DoWorkAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => this.RunAsync(async run =>
        {
            var discovery = serviceProvider.GetRequiredService<IAssetDiscoveryService>();
            var logger = serviceProvider.GetRequiredService<ILogger<AssetDiscoveryBackgroundTask>>();

            foreach (var source in serviceProvider.GetServices<IAssetDiscoverySource>())
            {
                IReadOnlyList<DiscoveredAsset> devices;

                try
                {
                    devices = await source.DiscoverAsync(cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError(exception, "The asset discovery source {Source} failed.", source.Name);

                    continue;
                }

                foreach (var device in devices)
                {
                    var result = await discovery.UpsertAsync(source.Name, device, cancellationToken);

                    if (result.Outcome is AssetDiscoveryOutcome.Created or AssetDiscoveryOutcome.Updated)
                    {
                        run.AddItems(1, "assets changed");
                    }
                }
            }
        });
}
