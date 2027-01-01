using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.SiteBuilding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Lets every profile that has the agents for it build a whole site: it gets the order of the work and the check of the pages,
/// and the answers of the agents come with what the site really has.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents, OrchardCoreFeatureIds.ContentTypes)]
public sealed class SiteBuildingStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IOrchestrationContextBuilderHandler, SiteBuildingOrchestrationHandler>();

        // The registry of the AI feature, which this module depends on, is registered already.
        if (services.LastOrDefault(service => service.ServiceType == typeof(IToolRegistry) && !service.IsKeyedService) is not { } registry)
        {
            return;
        }

        services.Replace(ServiceDescriptor.Describe(
            typeof(IToolRegistry),
            provider => new SiteAgentToolRegistry((IToolRegistry)(
                registry.ImplementationInstance ??
                registry.ImplementationFactory?.Invoke(provider) ??
                ActivatorUtilities.CreateInstance(provider, registry.ImplementationType))),
            registry.Lifetime));
    }
}
