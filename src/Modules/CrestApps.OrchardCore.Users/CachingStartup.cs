using CrestApps.OrchardCore.Users.Core.Handlers;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Handlers;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Registers services and configuration for the Caching feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DynamicCache)]
public sealed class CachingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IUserEventHandler, DefaultUserEventHandler>();
    }
}
