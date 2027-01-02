using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Registers the moving of stock between locations.
/// </summary>
public static class StockTransferServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IStockTransferService"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddStockTransfer(this IServiceCollection services)
    {
        services.TryAddScoped<IStockTransferService, StockTransferService>();

        return services;
    }
}
