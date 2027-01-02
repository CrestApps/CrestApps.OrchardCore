using CrestApps.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.NinjaOne;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// The NinjaOne provider.
/// </summary>
[Feature(RmmConstants.Features.NinjaOne)]
public sealed class NinjaOneStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRmmProvider<NinjaOneRmmProvider>();
}
