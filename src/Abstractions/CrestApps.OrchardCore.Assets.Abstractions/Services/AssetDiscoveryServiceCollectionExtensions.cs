using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// Registers discovery sources.
/// </summary>
public static class AssetDiscoveryServiceCollectionExtensions
{
    /// <summary>
    /// Registers a discovery source, which the discovery run reads.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAssetDiscoverySource<TSource>(this IServiceCollection services)
        where TSource : class, IAssetDiscoverySource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAssetDiscoverySource, TSource>());

        return services;
    }
}
