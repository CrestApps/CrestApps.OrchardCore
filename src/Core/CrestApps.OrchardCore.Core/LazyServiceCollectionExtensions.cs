using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers services a constructor may take as a <see cref="Lazy{T}"/>.
/// </summary>
public static class LazyServiceCollectionExtensions
{
    /// <summary>
    /// Lets a constructor take <c>Lazy&lt;TService&gt;</c>, which resolves the service the first time it is used. Use it
    /// where two services reach each other, such as an observer of a service that calls that service back: injecting the
    /// service itself would close a construction cycle, which fails (or hangs) every request that needs either.
    /// </summary>
    /// <remarks>
    /// Register it beside the service. A consumer in a module that can run without the service then takes
    /// <c>Lazy&lt;TService&gt; service = null</c> and gets <see langword="null"/> while the service's feature is off.
    /// </remarks>
    /// <typeparam name="TService">The service, or an <see cref="IEnumerable{T}"/> of its implementations.</typeparam>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddLazy<TService>(this IServiceCollection services)
        where TService : class
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped(serviceProvider => new Lazy<TService>(serviceProvider.GetRequiredService<TService>));

        return services;
    }
}
