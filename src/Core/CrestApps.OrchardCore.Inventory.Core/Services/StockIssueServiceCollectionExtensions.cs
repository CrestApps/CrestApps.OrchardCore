using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Registers the issue of stock.
/// </summary>
public static class StockIssueServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IStockIssueService"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddStockIssue(this IServiceCollection services)
    {
        services.TryAddScoped<IStockIssueService, StockIssueService>();

        return services;
    }

    /// <summary>
    /// Adds an observer of units issued.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddStockIssueObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IStockIssueObserver
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IStockIssueObserver, TObserver>());

        return services;
    }
}
