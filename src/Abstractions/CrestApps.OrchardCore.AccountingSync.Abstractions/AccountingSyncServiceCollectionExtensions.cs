using CrestApps.OrchardCore.AccountingSync.Services;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the extension points of accounting sync.
/// </summary>
public static class AccountingSyncServiceCollectionExtensions
{
    /// <summary>
    /// Registers an accounting package the site can sync with.
    /// </summary>
    /// <typeparam name="TProvider">The provider.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAccountingProvider<TProvider>(this IServiceCollection services)
        where TProvider : class, IAccountingProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAccountingProvider, TProvider>());

        return services;
    }

    /// <summary>
    /// Registers a source of prepaid revenue.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPrepaidRevenueSource<TSource>(this IServiceCollection services)
        where TSource : class, IPrepaidRevenueSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPrepaidRevenueSource, TSource>());

        return services;
    }

    /// <summary>
    /// Registers an observer of the accounting sync.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAccountingSyncObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IAccountingSyncObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAccountingSyncObserver, TObserver>());

        return services;
    }
}
