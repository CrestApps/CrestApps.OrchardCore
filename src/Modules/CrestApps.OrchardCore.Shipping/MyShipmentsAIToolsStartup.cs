using CrestApps.Core.AI;
using CrestApps.OrchardCore.Shipping.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Shipping;

/// <summary>
/// Registers <c>getMyOrderShipments</c> when the Shipping and AI features are on: the signed-in buyer's own view of the
/// shipments of one of their paid orders, as their order page shows them. It needs <c>ViewOwnOrders</c>, takes no user,
/// and reads someone else's order as not found.
/// </summary>
[Feature(ShippingConstants.Features.Shipping)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyShipmentsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyShipmentsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyShipmentsAIToolsStartup(IStringLocalizer<MyShipmentsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetMyOrderShipmentsTool>(GetMyOrderShipmentsTool.TheName)
            .WithTitle(S["Get My Order Shipments"])
            .WithDescription(S["Shows the shipments of one of the signed-in customer's own paid orders, by order id or number: carrier, tracking number and tracking link, tracking status and latest events, and when each shipped or was delivered. Acts only for the signed-in customer."])
            .WithCategory(S["Shipping"])
            .Selectable();
    }
}
