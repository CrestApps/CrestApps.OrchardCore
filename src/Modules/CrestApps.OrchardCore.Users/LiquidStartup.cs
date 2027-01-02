using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Liquid;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Users;

/// <summary>
/// Registers services and configuration for the Liquid feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Liquid)]
public sealed class LiquidStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddLiquidFilter<DisplayUserFullNameFilter>("display_name");
    }
}
