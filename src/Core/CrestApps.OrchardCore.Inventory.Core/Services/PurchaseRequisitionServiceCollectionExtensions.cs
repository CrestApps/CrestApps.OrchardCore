using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Registers requisition observers.
/// </summary>
public static class PurchaseRequisitionServiceCollectionExtensions
{
    /// <summary>
    /// Adds an observer of requisitions changing status.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPurchaseRequisitionObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IPurchaseRequisitionObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseRequisitionObserver, TObserver>());

        return services;
    }
}
