using CrestApps.Core.Services;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Lets users, the customers of the store, own assets: users are a party source (owner kind Customer, party kind User).
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Users)]
public sealed class CustomerOwnersStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddUserSearchService();
        services.AddPartySource<UserPartySource>();
    }
}
