using CrestApps.OrchardCore.Inventory.Handlers;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Works out a bundle's stock from its parts, and refreshes the bundles a product is in when its stock changes.
/// </summary>
[RequireFeatures(ProductConstants.Feature.Bundles)]
public sealed class BundlesStartup : StartupBase
{
    // Before the main startup, so bundles are answered for before the stock items.
    public override int Order => -10;

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<InventoryAvailabilityProvider>();
        services.AddScoped<IProductAvailabilityProvider, BundleAvailabilityProvider>();
        services.AddScoped<IStockLevelHandler, BundleSearchIndexHandler>();
    }
}
