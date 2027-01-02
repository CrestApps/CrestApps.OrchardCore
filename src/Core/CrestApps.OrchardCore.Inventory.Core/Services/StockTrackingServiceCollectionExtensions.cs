using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Registers serial and lot tracking.
/// </summary>
public static class StockTrackingServiceCollectionExtensions
{
    /// <summary>
    /// Registers the tracked unit store and manager, the tracker of issues and receipts, and the issue of stock. The
    /// feature that imports tracked units registers their rules (<c>TrackedUnitHandler</c>), so a recipe and the editor
    /// check the same set.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddStockTrackingCore(this IServiceCollection services)
    {
        services.TryAddScoped<TrackedUnitStore>();
        services.TryAddScoped<TrackedUnitManager>();
        services.TryAddScoped<CrestApps.Core.Services.ICatalogManager<TrackedUnit>>(serviceProvider => serviceProvider.GetRequiredService<TrackedUnitManager>());
        services.TryAddScoped<TrackedUnitTracker>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IStockUnitTracker, TrackedUnitTracker>(serviceProvider => serviceProvider.GetRequiredService<TrackedUnitTracker>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseOrderReceiptHandler, TrackedUnitTracker>(serviceProvider => serviceProvider.GetRequiredService<TrackedUnitTracker>()));
        services.AddStockIssue();

        return services;
    }
}
