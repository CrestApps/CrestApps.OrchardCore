using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Services;
using Microsoft.Extensions.AI;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Products.AI;

/// <summary>
/// Sets a product's upsells ("You may also like" on its page) and cross-sells (offered in the cart), as the
/// recommendation pickers store them (<see cref="ProductPickRules"/>: each product once, never the product itself, at most
/// <see cref="ProductPickRules.MaxRecommendations"/> of each). Stricter than the pickers: the product itself, more than
/// <see cref="ProductPickRules.MaxRecommendations"/> and an id that is not a product are refused. A list replaces the old
/// one; a list left out keeps its products. It needs <c>EditContent</c> on the product, and publishes the change unless asked to save a draft.
/// </summary>
internal sealed class SetProductRecommendationsTool : ProductsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductRecommendations";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts." },
            "upsellIds": {
              "type": "array",
              "items": { "type": "string" },
              "description": "The content item ids of the products shown on its page as You may also like, in order, replacing the old ones; at most 12. An empty list removes them."
            },
            "crossSellIds": {
              "type": "array",
              "items": { "type": "string" },
              "description": "The content item ids of the products offered with it in the cart, in order, replacing the old ones; at most 12. An empty list removes them."
            },
            "publish": { "type": "boolean", "description": "{{PublishDescription}}" }
          },
          "required": ["contentItemId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets a product's upsells (You may also like on its page) and cross-sells (offered in the cart), at most 12 each and never the product itself. A list replaces the old one; a list left out keeps its products. Publishes the change unless asked to save a draft.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (latest, _, error) = await LoadProductAsync(services, ReadString(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        if (!await IsAuthorizedAsync(services, caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        if (!Has(arguments, "upsellIds") && !Has(arguments, "crossSellIds"))
        {
            return "Nothing was changed: give upsellIds, crossSellIds or both.";
        }

        var stored = GetPart<ProductRecommendationsPart>(latest) ?? new ProductRecommendationsPart();
        var upsells = stored.UpsellIds ?? [];
        var crossSells = stored.CrossSellIds ?? [];

        foreach (var name in new[] { "upsellIds", "crossSellIds" }.Where(name => Has(arguments, name)))
        {
            if (ReadJson(arguments, name) is not { ValueKind: JsonValueKind.Array })
            {
                return $"Nothing was changed: {name} must be a list of content item ids; an empty list removes them.";
            }

            if (ReadTextList(arguments, name, out var ids) is { } listError)
            {
                return listError;
            }

            if (ids.Contains(latest.ContentItemId, StringComparer.Ordinal))
            {
                return "Nothing was changed: a product can't recommend itself.";
            }

            var cleaned = ProductPickRules.Clean(ids, latest.ContentItemId, int.MaxValue);

            if (cleaned.Count > ProductPickRules.MaxRecommendations)
            {
                return $"Nothing was changed: a product has at most {ProductPickRules.MaxRecommendations} {(name == "upsellIds" ? "upsells" : "cross-sells")}.";
            }

            var (products, productError) = await LoadPickedProductsAsync(services, cleaned);

            if (products is null)
            {
                return productError;
            }

            if (name == "upsellIds")
            {
                upsells = cleaned;
            }
            else
            {
                crossSells = cleaned;
            }
        }

        var (item, published, saveError) = await SaveProductAsync(services, caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<ProductRecommendationsPart>(recommendations =>
            {
                recommendations.UpsellIds = ProductPickRules.Clean(upsells, latest.ContentItemId, ProductPickRules.MaxRecommendations);
                recommendations.CrossSellIds = ProductPickRules.Clean(crossSells, latest.ContentItemId, ProductPickRules.MaxRecommendations);
            }));

        if (item is null)
        {
            return saveError;
        }

        var saved = GetPart<ProductRecommendationsPart>(item);

        return Json(new
        {
            contentItemId = item.ContentItemId,
            title = item.DisplayText,
            upsells = await NameProductsAsync(services, saved.UpsellIds),
            crossSells = await NameProductsAsync(services, saved.CrossSellIds),
            published,
            message = published ? "The upsells and cross-sells were saved and published." : "The upsells and cross-sells were saved in a draft; they show once the product is published.",
        });
    }
}
