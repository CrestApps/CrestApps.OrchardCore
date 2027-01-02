using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Liquid;
using OrchardCore.Modules;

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
