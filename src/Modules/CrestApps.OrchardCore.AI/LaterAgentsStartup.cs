using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI;

/// <summary>
/// Gives the profiles made from a template the agents of features that are turned on later.
/// </summary>
public sealed class LaterAgentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IFeatureEventHandler, LaterAgentsFeatureHandler>();
}
