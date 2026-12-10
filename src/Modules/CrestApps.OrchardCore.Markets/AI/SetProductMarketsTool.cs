using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Markets.Models;
using CrestApps.OrchardCore.Markets.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Markets.AI;

/// <summary>
/// Sets the markets a product is not sold in, as the product editor's "Not sold in" card stores them
/// (<see cref="ProductMarketsRules"/>): their shoppers see that it isn't sold there and can't add it to their cart. A market
/// is named by its id, its name or a country it covers. Stricter than the card, which drops what it doesn't know: an unknown
/// market is refused. Left out, the list is only shown. It needs <c>EditContent</c> on the product, and saves through
/// <see cref="ProductChangeService"/>, published unless a draft is asked for.
/// </summary>
internal sealed class SetProductMarketsTool : MarketsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductMarkets";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts." },
            "notSoldIn": {
              "type": "array",
              "items": { "type": "string" },
              "description": "The markets the product is not sold in, by id, name or a two-letter country they cover, replacing the old ones; an empty list sells it in every market. Leave it out to see the product's markets without changing them."
            },
            "publish": { "type": "boolean", "description": "{{ProductChangeService.PublishDescription}}" }
          },
          "required": ["contentItemId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets the markets a product is not sold in (by market id, name or a country they cover): their shoppers see that it isn't sold there and can't add it to their cart. An empty list sells it everywhere; left out, the product's markets are only shown. Publishes the change unless asked to save a draft.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var changes = ProductChangeService.From(services);
        var (latest, _, error) = await changes.LoadAsync(ReadString(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        if (!await IsAuthorizedAsync(services, caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        var markets = (await services.GetRequiredService<IMarketStore>().GetAllAsync(cancellationToken))
            .OrderBy(market => market.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (!Has(arguments, "notSoldIn"))
        {
            return Describe(latest, latest.TryGet<ProductMarketsPart>(out var current) ? current.NotSoldIn : [], markets, published: null, "These are the markets the product is not sold in; nothing was changed.");
        }

        if (ReadJson(arguments, "notSoldIn") is not { ValueKind: JsonValueKind.Array } list)
        {
            return "Nothing was changed: notSoldIn must be a list of markets; an empty list sells the product in every market.";
        }

        var ids = new List<string>();

        foreach (var entry in list.EnumerateArray())
        {
            var value = ToText(entry);

            if (value is null)
            {
                continue;
            }

            var market = Find(markets, value);

            if (market is null)
            {
                return markets.Count == 0
                    ? "Nothing was changed: the store has no markets. Add them first (the market record kind)."
                    : $"Nothing was changed: no market is '{value}'. Markets: {string.Join(", ", markets.Select(option => $"{option.Name} ({option.ItemId})"))}.";
            }

            ids.Add(market.ItemId);
        }

        var known = markets.Select(market => market.ItemId).ToHashSet(StringComparer.Ordinal);
        var notSoldIn = ProductMarketsRules.Clean(ids, known);
        var (item, published, saveError) = await changes.SaveAsync(caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<ProductMarketsPart>(part => part.NotSoldIn = notSoldIn));

        if (item is null)
        {
            return saveError;
        }

        return Describe(item, notSoldIn, markets, published, published
            ? "The product's markets were saved and published."
            : "The product's markets were saved in a draft; they apply once the product is published.");
    }

    // A market by its id, its name, or a two-letter country it covers.
    private static Market Find(IReadOnlyList<Market> markets, string value)
        => markets.FirstOrDefault(market => string.Equals(market.ItemId, value, StringComparison.Ordinal)) ??
            markets.FirstOrDefault(market => string.Equals(market.Name, value, StringComparison.OrdinalIgnoreCase)) ??
            (value.Length == 2 ? markets.FirstOrDefault(market => market.Covers(value)) : null);

    private static string Describe(ContentItem item, IEnumerable<string> notSoldIn, IReadOnlyList<Market> markets, bool? published, string message)
    {
        var excluded = (notSoldIn ?? []).ToHashSet(StringComparer.Ordinal);

        return Json(new
        {
            contentItemId = item.ContentItemId,
            title = item.DisplayText,
            notSoldIn = markets.Where(market => excluded.Contains(market.ItemId)).Select(market => new { id = market.ItemId, name = market.Name }),
            soldIn = markets.Where(market => !excluded.Contains(market.ItemId)).Select(market => new { id = market.ItemId, name = market.Name, enabled = market.IsEnabled }),
            published,
            message,
        });
    }
}
