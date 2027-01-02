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

    /// <summary>
    /// Registers supplier price lists: their store, manager and the price service. The feature that carries the
    /// <c>SupplierPrices</c> recipe step registers their rules (<c>SupplierPriceListHandler</c>), shared by the
    /// supplier's editor and the recipe step. Needs an <see cref="ISupplierDirectory"/>, which the Purchase Orders
    /// feature registers when the Accounts feature is on.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddSupplierPriceListsCore(this IServiceCollection services)
    {
        services.TryAddScoped<SupplierPriceListStore>();
        services.TryAddScoped<SupplierPriceListManager>();
        services.TryAddScoped<ICatalogManager<SupplierPriceList>>(serviceProvider => serviceProvider.GetRequiredService<SupplierPriceListManager>());
        services.TryAddScoped<ISupplierPriceService, SupplierPriceService>();

        return services;
    }
}
