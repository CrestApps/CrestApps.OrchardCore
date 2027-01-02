using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Tracking;
using CrestApps.OrchardCore.Orders.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// The serial numbers of orders, which the order and shipment handlers use when Orders and Serial and Lot Tracking are
/// both on.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(OrderConstants.Features.Orders)]
public sealed class OrderTrackingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<SerialOrderSales>();
    }
}
