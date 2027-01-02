using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Tracking;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Shipping.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// The serial numbers of shipments, when Serial and Lot Tracking is on: a picker on the shipment form, the units
/// received first for a line left empty, the units issued to the order line and the buyer when the shipment leaves, and
/// back in stock when it comes back.
/// </summary>
[RequireFeatures(OrderConstants.Features.Orders, ShippingConstants.Features.Shipping)]
public sealed class OrderShippingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<SerialShipmentHandler>();
        services.AddScoped<IShipmentEventHandler>(serviceProvider => serviceProvider.GetRequiredService<SerialShipmentHandler>());
        services.AddScoped<IShipmentSerialNumbers>(serviceProvider => serviceProvider.GetRequiredService<SerialShipmentHandler>());
        services.Configure<SerialNumberSearchOptions>(options => options.Permissions.Add(ShippingPermissions.FulfillOrders));
    }
}
