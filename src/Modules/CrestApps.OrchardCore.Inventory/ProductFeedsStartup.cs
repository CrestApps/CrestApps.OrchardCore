using CrestApps.OrchardCore.Inventory.Handlers;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Products.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Builds the product feeds again when stock changes, since they show each product's availability and units left.
/// </summary>
[RequireFeatures(ProductConstants.Feature.Feeds)]
public sealed class ProductFeedsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IStockLevelHandler, ProductFeedStockHandler>();
}
