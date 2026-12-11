using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Inventory.AI;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Registers the product stock tools when the Inventory and AI features are on: <c>setProductStockTracking</c>, how a
/// product's stock is kept, which needs <c>EditContent</c> on the product and publishes the change unless asked to save a draft, and
/// <c>exportStockLevels</c>, the link of the stock CSV, which needs <c>ViewInventory</c>. The generic content tool no
/// longer changes the Inventory part, so its rules can't be skipped.
/// </summary>
[Feature(InventoryConstants.Features.Inventory)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ProductStockAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductStockAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProductStockAIToolsStartup(IStringLocalizer<ProductStockAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetProductStockTrackingTool>(SetProductStockTrackingTool.TheName)
            .WithTitle(S["Set Product Stock Tracking"])
            .WithDescription(S["Turns stock counting on or off for a product and sets whether it can be sold when none is left (backorders), its low-stock threshold (or the site's default) and its release date, before which buyers pre-order it. Fields left out keep their values. Publishes the change unless asked to save a draft. The counts themselves are changed with adjustStock or importStockCounts."])
            .WithCategory(S["Inventory"])
            .Selectable();

        services.AddCoreAITool<ExportStockLevelsTool>(ExportStockLevelsTool.TheName)
            .WithTitle(S["Export Stock Levels"])
            .WithDescription(S["Returns a download link for the stock CSV: one line per product or variant counted, with SKU, title, ids, units on hand, held and available and the low-stock threshold. It is the same format the Inventory page's import and importStockCounts read, so counts can be changed in a spreadsheet and set back."])
            .WithCategory(S["Inventory"])
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(InventoryPart),
            "the product's Inventory card checks the low-stock threshold and keeps the release date as a day",
            SetProductStockTrackingTool.TheName);
    }
}

/// <summary>
/// Registers <c>subscribeToStockAlert</c> when the Stock Alerts and AI features are on: a shopper's request for a
/// back-in-stock email, as the product page's form takes it, with the same limits. The shopper does not need to be
/// signed in.
/// </summary>
[Feature(InventoryConstants.Features.StockAlerts)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class StockAlertsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StockAlertsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StockAlertsAIToolsStartup(IStringLocalizer<StockAlertsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SubscribeToStockAlertTool>(SubscribeToStockAlertTool.TheName)
            .WithTitle(S["Subscribe to Stock Alert"])
            .WithDescription(S["For a shopper, who need not be signed in: asks for one email to their address when a sold-out product or variant can be bought again. Only for an item that can't be bought now; one request per email address and item."])
            .WithCategory(S["Inventory"])
            .Selectable();
    }
}
