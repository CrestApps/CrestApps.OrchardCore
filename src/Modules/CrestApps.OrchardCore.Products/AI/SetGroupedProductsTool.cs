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
/// Sets the products a grouped product shows together on its page, for shoppers to buy in the quantities they choose, as
/// the Grouped Products picker stores them (<see cref="ProductPickRules"/>: each product once, never the group itself, at
/// most <see cref="ProductGroupPart.MaxProducts"/>). Stricter than the picker: the group itself, more than
/// <see cref="ProductGroupPart.MaxProducts"/> products and an id that is not a product are refused. The list replaces the old
/// one. It needs <c>EditContent</c> on the product, and publishes the change unless asked to save a draft.
/// </summary>
internal sealed class SetGroupedProductsTool : ProductsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setGroupedProducts";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The grouped product's content item id, from listProducts." },
            "productIds": {
              "type": "array",
              "items": { "type": "string" },
              "description": "The content item ids of the products shown together, in order, replacing the old ones; at most 20. An empty list makes it a single product again, which then needs a price of its own."
            },
            "publish": { "type": "boolean", "description": "{{PublishDescription}}" }
          },
          "required": ["contentItemId", "productIds"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets the products a grouped product shows together on its page, for shoppers to buy in the quantities they choose (at most 20, never the group itself). The list replaces the old one; an empty list makes it a single product again. Publishes the change unless asked to save a draft.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (latest, type, error) = await LoadProductAsync(services, ReadString(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        if (!await IsAuthorizedAsync(services, caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        if (ReadJson(arguments, "productIds") is not { ValueKind: JsonValueKind.Array })
        {
            return "Nothing was changed: productIds must be a list of content item ids; an empty list removes them.";
        }

        if (ReadTextList(arguments, "productIds", out var ids) is { } listError)
        {
            return listError;
        }

        if (ids.Contains(latest.ContentItemId, StringComparer.Ordinal))
        {
            return "Nothing was changed: a grouped product can't show itself.";
        }

        var productIds = ProductPickRules.Clean(ids, latest.ContentItemId, int.MaxValue);

        if (productIds.Count > ProductGroupPart.MaxProducts)
        {
            return $"Nothing was changed: a grouped product shows at most {ProductGroupPart.MaxProducts} products.";
        }

        var (products, productError) = await LoadPickedProductsAsync(services, productIds);

        if (products is null)
        {
            return productError;
        }

        // A group that no longer sells other products is sold by itself, and then needs its own price.
        var product = GetPart<ProductPart>(latest) ?? new ProductPart();

        if (productIds.Count == 0 && product.Price is null && product.RequiresPrice(GetProductSettings(type)))
        {
            return "Nothing was changed: without grouped products the product is sold by itself and needs a price. Set its price with saveProduct first.";
        }

        var (item, published, saveError) = await SaveProductAsync(services, caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<ProductGroupPart>(group => group.ProductIds = ProductPickRules.Clean(productIds, latest.ContentItemId, ProductGroupPart.MaxProducts)));

        if (item is null)
        {
            return saveError;
        }

        return Json(new
        {
            contentItemId = item.ContentItemId,
            title = item.DisplayText,
            groupedProducts = productIds.Select(id => new { contentItemId = id, title = products[id].DisplayText }),
            published,
            message = published ? "The grouped products were saved and published." : "The grouped products were saved in a draft; the page shows them once the product is published.",
        });
    }
}
