using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Registers purchase order handlers.
/// </summary>
public static class PurchaseOrderHandlerServiceCollectionExtensions
{
    /// <summary>
    /// Adds a handler of purchase orders being marked ordered.
    /// </summary>
    /// <typeparam name="THandler">The handler.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPurchaseOrderHandler<THandler>(this IServiceCollection services)
        where THandler : class, IPurchaseOrderHandler
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseOrderHandler, THandler>());

        return services;
    }

    /// <summary>
    /// Adds a handler of stock received for purchase orders.
    /// </summary>
    /// <typeparam name="THandler">The handler.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPurchaseOrderReceiptHandler<THandler>(this IServiceCollection services)
        where THandler : class, IPurchaseOrderReceiptHandler
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseOrderReceiptHandler, THandler>());

        return services;
    }
}
