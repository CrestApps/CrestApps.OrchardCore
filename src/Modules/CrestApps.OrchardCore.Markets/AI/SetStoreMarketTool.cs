using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Markets.Models;
using CrestApps.OrchardCore.Markets.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Markets.AI;

/// <summary>
/// For a shopper: gives the link that switches the market (country and currency) they shop in, as the storefront's market
/// picker does (the <see cref="MarketsConstants.SwitchRouteName"/> link of <c>MarketController</c>). The market a shopper
/// shops in is kept in a cookie of their browser, which the chat can't set, so the tool never sets one: the shopper opens
/// the link. Only the markets that are on are offered (<see cref="ShopperMarketService.GetMarketsAsync"/>); a market is named
/// by its id, its name or a country it covers, and <c>none</c> goes back to the store's own prices. Left out, the tool lists
/// the markets with their links. It serves any visitor of the store, signed in or not.
/// </summary>
internal sealed class SetStoreMarketTool : MarketsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setStoreMarket";

    /// <summary>
    /// The value that switches back to the store's own prices.
    /// </summary>
    public const string NoMarket = "none";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "market": {
          "type": "string",
          "description": "The market to shop in: its id, its name, or a two-letter country it covers, such as DE. none goes back to the store's own prices. Leave it out to list the markets."
        },
        "returnUrl": {
          "type": "string",
          "description": "The store page to come back to after switching, as a path of this site such as /products/mug. Default the home page."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "For a shopper: gives the link that switches the market (country and currency) they shop in; opening it switches the store's prices and language. The switch is kept in their browser, so give them the link. Without a market it lists the markets and their links.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override bool ForShoppers => true;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;

        if (httpContext is null)
        {
            return "Nothing was done: the market is switched by a visitor of the store's pages.";
        }

        var shopperMarkets = services.GetRequiredService<ShopperMarketService>();
        var markets = await shopperMarkets.GetMarketsAsync(cancellationToken);

        if (markets.Count == 0)
        {
            return "The store sells in one currency only: it has no markets to switch to.";
        }

        var returnUrl = ReadString(arguments, "returnUrl");

        // Only a page of this site: the switch goes back to it, as the picker does.
        if (returnUrl is not null && (!returnUrl.StartsWith('/') || returnUrl.StartsWith("//", StringComparison.Ordinal) || returnUrl.StartsWith("/\\", StringComparison.Ordinal)))
        {
            return "Nothing was done: returnUrl must be a path of this site, such as /products/mug.";
        }

        var current = await shopperMarkets.GetCurrentAsync(cancellationToken);
        var value = ReadString(arguments, "market");

        if (value is null)
        {
            return Json(new
            {
                current = current is null ? null : new { id = current.ItemId, name = current.Name, currency = current.Currency },
                markets = markets.Select(market => new
                {
                    id = market.ItemId,
                    name = market.Name,
                    currency = market.Currency,
                    countries = market.Countries,
                    switchUrl = GetSwitchUrl(services, httpContext, market.ItemId, returnUrl),
                }),
                storePrices = GetSwitchUrl(services, httpContext, string.Empty, returnUrl),
                message = "Give the shopper the link of the market they want; opening it switches the store to that market.",
            });
        }

        if (string.Equals(value, NoMarket, StringComparison.OrdinalIgnoreCase))
        {
            return Json(new
            {
                market = (object)null,
                switchUrl = GetSwitchUrl(services, httpContext, string.Empty, returnUrl),
                message = "Give the shopper this link: opening it switches the store back to its own prices.",
            });
        }

        var target = Find(markets, value);

        if (target is null)
        {
            return $"No market is '{value}'. The store sells in: {string.Join(", ", markets.Select(market => $"{market.Name} ({market.Currency})"))}.";
        }

        return Json(new
        {
            market = new { id = target.ItemId, name = target.Name, currency = target.Currency, countries = target.Countries },
            alreadyCurrent = current?.ItemId == target.ItemId ? true : (bool?)null,
            switchUrl = GetSwitchUrl(services, httpContext, target.ItemId, returnUrl),
            message = $"Give the shopper this link: opening it switches the store to {target.Name}, with prices in {target.Currency}.",
        });
    }

    // A market by its id, its name, or a two-letter country it covers.
    private static Market Find(IReadOnlyList<Market> markets, string value)
        => ShopperMarketService.Find(markets, value) ??
            markets.FirstOrDefault(market => string.Equals(market.Name, value, StringComparison.OrdinalIgnoreCase));

    // The storefront's switch link, through its route; built from the site's path when the routes are not at hand.
    private static string GetSwitchUrl(IServiceProvider services, HttpContext httpContext, string marketId, string returnUrl)
    {
        var values = new RouteValueDictionary { ["marketId"] = marketId };

        if (returnUrl is not null)
        {
            values["returnUrl"] = returnUrl;
        }

        var path = services.GetService<LinkGenerator>()?.GetPathByName(httpContext, MarketsConstants.SwitchRouteName, values);

        if (path is not null)
        {
            return path;
        }

        var query = QueryString.Create(values.Select(entry => new KeyValuePair<string, string>(entry.Key, entry.Value?.ToString())));

        return $"{httpContext.Request.PathBase}/market/switch{query}";
    }
}
