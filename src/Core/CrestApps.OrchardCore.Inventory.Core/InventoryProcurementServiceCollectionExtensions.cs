using CrestApps.Core.Handlers;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Numbering;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the procurement services of Inventory.
/// </summary>
public static class InventoryProcurementServiceCollectionExtensions
{
    /// <summary>
    /// Registers purchase requisitions: their store, manager, number series, access rule and commands. The feature that
    /// imports requisitions registers their rules (<c>PurchaseRequisitionHandler</c>), so a recipe and the editor check
    /// the same set.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPurchaseRequisitionsCore(this IServiceCollection services)
    {
        services.TryAddScoped<PurchaseRequisitionStore>();
        services.TryAddScoped<PurchaseRequisitionManager>();
        services.TryAddScoped<ICatalogManager<PurchaseRequisition>>(serviceProvider => serviceProvider.GetRequiredService<PurchaseRequisitionManager>());
        services.TryAddScoped<IPurchaseRequisitionAccessService, PurchaseRequisitionAccessService>();
        services.TryAddScoped<PurchaseRequisitionService>();
        services.TryAddScoped<IPurchaseRequisitionService>(serviceProvider => serviceProvider.GetRequiredService<PurchaseRequisitionService>());
        services.AddStockIssue();
        services.TryAddScoped<IPurchaseRequisitionDelivery, PurchaseRequisitionDelivery>();
        services.AddNumberSequence();
        services.AddNumberSeries(
            InventoryConstants.RequisitionNumberSeries,
            LocalizationSource.Create("Purchase requisitions", typeof(InventoryProcurementServiceCollectionExtensions)),
            new NumberSeriesFormat("PR-{seq}", 1001));

        return services;
    }
}
