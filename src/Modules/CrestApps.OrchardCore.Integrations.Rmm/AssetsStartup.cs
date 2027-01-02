using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// With Assets on, RMM devices become assets through asset discovery, and an alert's ticket is linked to its device's
/// asset.
/// </summary>
[RequireFeatures(AssetsConstants.Features.Discovery)]
public sealed class AssetsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAssetDiscoverySource<RmmAssetDiscoverySource>();
        services.AddRmmObserver<RmmAlertAssetLinker>();
    }
}
