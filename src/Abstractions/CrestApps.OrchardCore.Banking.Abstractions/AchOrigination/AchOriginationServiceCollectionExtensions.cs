using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Banking.AchOrigination;

/// <summary>
/// Registers what other features add to ACH Origination.
/// </summary>
public static class AchOriginationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the handler of the entries a feature sends, which hears when one is returned.
    /// </summary>
    /// <typeparam name="THandler">The handler.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAchEntryHandler<THandler>(this IServiceCollection services)
        where THandler : class, IAchEntryHandler
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAchEntryHandler, THandler>());

        return services;
    }

    /// <summary>
    /// Registers an observer of bank files, returns and notices of change.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAchOriginationObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IAchOriginationObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAchOriginationObserver, TObserver>());

        return services;
    }
}
