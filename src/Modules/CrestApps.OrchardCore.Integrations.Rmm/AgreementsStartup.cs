using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// With Agreements on, an agreement's recurring line can bill per RMM device of its account.
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddAdditionQuantitySource<RmmDeviceQuantitySource>();
}
