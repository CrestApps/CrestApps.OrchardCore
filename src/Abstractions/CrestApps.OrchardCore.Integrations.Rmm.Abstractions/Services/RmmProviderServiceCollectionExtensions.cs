using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// Registers RMM providers and observers.
/// </summary>
public static class RmmProviderServiceCollectionExtensions
{
    /// <summary>
    /// Registers an RMM provider.
    /// </summary>
    /// <typeparam name="TProvider">The provider.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddRmmProvider<TProvider>(this IServiceCollection services)
        where TProvider : class, IRmmProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRmmProvider, TProvider>());

        return services;
    }

    /// <summary>
    /// Registers an RMM observer.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddRmmObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IRmmObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRmmObserver, TObserver>());

        return services;
    }
}
