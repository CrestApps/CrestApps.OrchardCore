using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.BackgroundTasks;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Services;
using OrchardCore.BackgroundTasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Registers Asset Discovery: the upsert of discovered devices by external key, and the hourly run of the discovery
/// sources other modules register.
/// </summary>
[Feature(AssetsConstants.Features.Discovery)]
public sealed class DiscoveryStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<IAssetDiscoveryService, AssetDiscoveryService>();
        services.AddSingleton<IBackgroundTask, AssetDiscoveryBackgroundTask>();
    }
}
