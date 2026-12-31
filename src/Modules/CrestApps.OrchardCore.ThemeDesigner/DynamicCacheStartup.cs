using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DynamicCache;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// Keeps previews out of the cache the visitors' pages come from.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DynamicCache)]
public sealed class DynamicCacheStartup : StartupBase
{
    // After Dynamic Cache has registered the service this one wraps.
    public override int Order => 100;

    public override void ConfigureServices(IServiceCollection services)
    {
        var inner = services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(IDynamicCacheService));

        if (inner is null)
        {
            return;
        }

        services.Remove(inner);
        services.AddScoped<IDynamicCacheService>(serviceProvider => new ThemePreviewDynamicCacheService(
            (IDynamicCacheService)(inner.ImplementationInstance ??
                inner.ImplementationFactory?.Invoke(serviceProvider) ??
                ActivatorUtilities.CreateInstance(serviceProvider, inner.ImplementationType)),
            serviceProvider));
    }
}
