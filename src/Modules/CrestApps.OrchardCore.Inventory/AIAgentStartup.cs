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
            agent.DisplayText = S["Inventory Agent"];
            agent.Description = S["Works with the store's stock and purchase orders: looks up what is on hand, held and available, receives, adjusts, counts and moves stock between locations, imports stock counts and gives the stock CSV to download, sets whether a product's stock is counted, its backorders, low-stock threshold and release date, manages stock locations, and creates, orders, receives, cancels and deletes purchase orders. Hand it any job about stock levels, how a product's stock is kept, stock locations or buying stock from suppliers. Pass the SKUs or products, the locations, the quantities, the dates and the reason the user gave."];
            agent.Instructions = """
                You work with the store's stock and purchase orders.
                - Find the stock item with listStockItems or getStockItem, and the location with listStockLocations, before you change stock.
                - Give every stock change the reason the job states. When no reason is given, say so instead of making one up.
                - To move units between locations, use transferStock; it keeps the total on hand the same.
                - setProductStockTracking changes how a product's stock is kept (counted or not, backorders, low-stock threshold, release date), not the counts. It publishes the change unless the job asks for a draft.
                - exportStockLevels gives a link to the stock CSV; importStockCounts sets counts back from its SKU and units on hand.
                - Read a purchase order with getPurchaseOrder before you mark it ordered, receive it or cancel it.
                """;

            agent.AddTools(
                ListStockItemsTool.TheName,
                GetStockItemTool.TheName,
                AdjustStockTool.TheName,
                TransferStockTool.TheName,
                ImportStockCountsTool.TheName,
                ExportStockLevelsTool.TheName,
                SetProductStockTrackingTool.TheName,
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

            agent.AddSupportingTools("listProducts");
        });
    }
}
