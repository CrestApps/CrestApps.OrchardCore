using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Markets.AI;
using CrestApps.OrchardCore.Markets.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Markets;

/// <summary>
/// Registers the market tools of the catalog and the storefront (issue #1412, M3 and M8) when the Markets and AI Agent
/// features are on: <c>setProductMarkets</c>, which needs <c>EditContent</c> on the product and publishes the change unless asked to save a draft, and <c>setStoreMarket</c>, which gives a shopper the link that switches their market and never sets the cookie
/// itself. The generic content tool leaves a product's "Not sold in" markets to <c>setProductMarkets</c>.
/// </summary>
[Feature(MarketsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MarketsShopAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarketsShopAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MarketsShopAIToolsStartup(IStringLocalizer<MarketsShopAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetProductMarketsTool>(SetProductMarketsTool.TheName)
            .WithTitle(S["Set Product Markets"])
            .WithDescription(S["Sets the markets a product is not sold in, by market id, name or a country they cover; their shoppers see that it isn't sold there. Left out, it shows the product's markets. Publishes the change unless asked to save a draft."])
            .WithCategory(S["Markets"])
            .Selectable();

        services.AddCoreAITool<SetStoreMarketTool>(SetStoreMarketTool.TheName)
            .WithTitle(S["Set Store Market"])
            .WithDescription(S["For a shopper: gives the link that switches the market (country and currency) they shop in, or lists the markets with their links. The chat never switches it itself: the shopper opens the link."])
            .WithCategory(S["Markets"])
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(ProductMarketsPart),
            "the product's Not sold in card keeps only markets that exist",
            SetProductMarketsTool.TheName);
    }
}
