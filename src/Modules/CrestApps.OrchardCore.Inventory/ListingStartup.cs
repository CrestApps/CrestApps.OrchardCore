using CrestApps.OrchardCore.Inventory.Handlers;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Products.Core.Listing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Says in product search records what is in stock, for the listings' "In stock" filter, and keeps it current.
/// </summary>
[RequireFeatures(ProductConstants.Feature.Listing)]
public sealed class ListingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IProductSearchDocumentContributor, InventorySearchDocumentContributor>();
        services.AddScoped<IStockLevelHandler, StockSearchIndexHandler>();
    }
}
