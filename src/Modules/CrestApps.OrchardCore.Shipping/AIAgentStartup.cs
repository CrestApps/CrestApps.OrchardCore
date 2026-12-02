using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.Shipping.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Shipping;

/// <summary>
/// Adds the Fulfillment Agent while the Shipping and AI features are on. The order and fulfillment partner tools join
/// when their features are on.
/// </summary>
[Feature(ShippingConstants.Features.Shipping)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "fulfillment-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Fulfillment Agent"];
            agent.Description = S["Works with getting orders to buyers: shows what an order still has to ship and its shipments with tracking, creates shipments, ships them with a carrier and tracking number, marks them delivered or returned, deletes ones that haven't left, gets carrier label rates and buys labels, tests the shipping rates of a destination, and sends paid orders to fulfillment partners and lists those requests. Hand it any job about shipping an order, shipments, tracking numbers, carrier labels, shipping rates or fulfillment partners. Pass the order number or id, the lines and quantities, the carrier and tracking number, and the destination the user gave."];
            agent.Instructions = """
                You work with the store's shipments, carrier labels and fulfillment partners.
                - Read the order with getOrder and what it still has to ship with getOrderFulfillment before you create, ship or change a shipment.
                - To ship with a carrier and tracking number the job gives, use createShipment and then shipShipment, or shipShipment with the order to ship everything still to ship in one step.
                - To buy a label, get the quotes for the pending shipment with getShipmentLabelRates and pass the chosen quote id to buyShipmentLabel with a new idempotency key. A bought label costs money and can't be refunded here.
                - deleteShipment works only on a shipment that hasn't left. Mark one that came back as returned with updateShipmentStatus, so its items can be shipped again.
                - testShippingRates shows what a destination would pay without placing an order; use it to check rates.
                - Check an order with listFulfillmentRequests before sendOrderToFulfillmentPartners; once sent, the partner makes and ships the items.
                """;

            agent.AddTools(
                "getOrder",
                GetOrderFulfillmentTool.TheName,
                CreateShipmentTool.TheName,
                GetShipmentLabelRatesTool.TheName,
                BuyShipmentLabelTool.TheName,
                ShipShipmentTool.TheName,
                UpdateShipmentStatusTool.TheName,
                DeleteShipmentTool.TheName,
                TestShippingRatesTool.TheName,
                "listFulfillmentRequests",
                "sendOrderToFulfillmentPartners");
        });
    }
}
