using CrestApps.OrchardCore.Inventory.Handlers;
using CrestApps.OrchardCore.Inventory.BackgroundTasks;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Inventory.Tracking;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// The order integration, registered only when the Orders feature is on, so Inventory runs without the store: holds
/// stock for orders while they are paid for, sells it when they are paid, and releases it otherwise, and gives the
/// site's own locations to order returns and shipping as the places orders are fulfilled from.
/// </summary>
[RequireFeatures(OrderConstants.Features.Orders)]
public sealed class OrdersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IFulfillmentLocationProvider>(serviceProvider => serviceProvider.GetRequiredService<InventoryLocationService>());
        services.AddScoped<IOrderEventHandler, InventoryOrderEventHandler>();
        services.AddSingleton<IBackgroundTask, ExpiredStockHoldsBackgroundTask>();

        // The serial numbers of orders, which do nothing unless Serial and Lot Tracking is on: an order nobody ships
        // hands over its serialized units when it is paid, and an order returned, or canceled or refunded with its
        // stock put back, puts their serial numbers back in stock.
        services.TryAddScoped<SerialOrderSales>();
        services.AddScoped<IOrderEventHandler, SerialOrderEventHandler>();
    }
}
