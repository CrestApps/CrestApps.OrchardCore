using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Inventory.AI;
using CrestApps.OrchardCore.Inventory.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Adds the Inventory Agent while the Inventory and AI features are on. The purchase order tools join when Purchase
/// Orders is on.
/// </summary>
[Feature(InventoryConstants.Features.Inventory)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "inventory-agent";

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
            agent.DisplayText = S["Inventory agent"];
            agent.Description = S["Works with the store's stock and purchase orders: looks up what is on hand, held and available, receives, adjusts, counts and moves stock between locations, imports stock counts, manages stock locations, and creates, orders, receives, cancels and deletes purchase orders. Hand it any job about stock levels, stock locations or buying stock from suppliers. Pass the SKUs or products, the locations, the quantities and the reason the user gave."];
            agent.Instructions = """
                You work with the store's stock and purchase orders.
                - Find the stock item with listStockItems or getStockItem, and the location with listStockLocations, before you change stock.
                - Before anything is ordered again, look at what is already on its way (incoming) and at the product's own fields: who supplies it, the pack it comes in, the supplier's minimum, whether it is discontinued. See with listPurchaseOrders whether a draft for the supplier is waiting. Start one purchase order per supplier, with lines for its items only, and say which items you left out and why.
                - Goods that arrive for a purchase order are received with receivePurchaseOrder, never with adjustStock. Find the order with listPurchaseOrders, by its supplier or by what is on it.
                - Give every stock change the reason the job states. When no reason is given, say so instead of making one up.
                - To move units between locations, use transferStock; it keeps the total on hand the same.
                - Read a purchase order with getPurchaseOrder before you mark it ordered, receive it or cancel it.
                """;

            agent.AddTools(
                ListStockItemsTool.TheName,
                GetStockItemTool.TheName,
                AdjustStockTool.TheName,
                TransferStockTool.TheName,
                ImportStockCountsTool.TheName,
                SyncInventoryTool.TheName,
                ListStockLocationsTool.TheName,
                SaveStockLocationTool.TheName,
                DeleteStockLocationTool.TheName,
                ListPurchaseOrdersTool.TheName,
                GetPurchaseOrderTool.TheName,
                SavePurchaseOrderTool.TheName,
                MarkPurchaseOrderOrderedTool.TheName,
                ReceivePurchaseOrderTool.TheName,
                CancelPurchaseOrderTool.TheName,
                DeletePurchaseOrderTool.TheName);
        });
    }
}
