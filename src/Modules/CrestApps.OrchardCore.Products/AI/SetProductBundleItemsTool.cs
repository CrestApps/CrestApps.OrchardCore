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
/// Sets the products a bundle is made of and how many of each, with the bundle editor's rules
/// (<see cref="ProductBundleRules"/>): from 1 to 100 of each, never the bundle itself, no product sold in variants (a bundle
/// can't say which variant it holds), no bundle inside a bundle, and at most <see cref="ProductBundlePart.MaxItems"/>
/// products; the same product twice is one row with both quantities. Stricter than the editor, which drops what it can't
/// use: a row that breaks a rule, more than <see cref="ProductBundlePart.MaxItems"/> products, and an id that is not a
/// product are refused. The list replaces the old one. It needs <c>EditContent</c> on the bundle, and publishes the change unless asked to save a draft.
/// </summary>
internal sealed class SetProductBundleItemsTool : ProductsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductBundleItems";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The bundle's content item id, from listProducts." },
            "items": {
              "type": "array",
              "description": "The products in the bundle, replacing the old ones; an empty list makes it a single product again. At most 10 products, none sold in variants and none a bundle itself.",
              "items": {
                "type": "object",
                "properties": {
                  "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts." },
                  "quantity": { "type": "integer", "description": "How many of it the bundle holds, from 1 to 100. Default 1." }
                },
                "required": ["contentItemId"],
                "additionalProperties": false
              }
            },
            "publish": { "type": "boolean", "description": "{{PublishDescription}}" }
          },
          "required": ["contentItemId", "items"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets the products a bundle (kit) is made of and how many of each, with the bundle editor's checks: 1 to 100 of each, at most 10 products, no product sold in variants, no bundle inside a bundle, never the bundle itself. The list replaces the old one; an empty list makes it a single product again. Publishes the change unless asked to save a draft.";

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

        if (ReadJson(arguments, "items") is not { ValueKind: JsonValueKind.Array } list || list.EnumerateArray().Any(row => row.ValueKind != JsonValueKind.Object))
        {
            return "Nothing was changed: items must be a list of products with their quantity; an empty list empties the bundle.";
        }

        var rows = new List<(string ContentItemId, int? Quantity)>();

        foreach (var row in list.EnumerateArray())
        {
            var id = row.TryGetProperty("contentItemId", out var idValue) ? ToText(idValue) : null;

            if (id is null)
            {
                return "Nothing was changed: every item needs the product's contentItemId.";
            }

            int? quantity = null;

            if (row.TryGetProperty("quantity", out var quantityValue) && quantityValue.ValueKind != JsonValueKind.Null)
            {
                if (!TryReadDecimal(quantityValue, out var number) || number != decimal.Truncate(number))
                {
                    return $"Nothing was changed: the quantity of '{id}' must be a whole number from 1 to {ProductBundleRules.MaxQuantity}.";
                }

                quantity = (int)Math.Clamp(number, int.MinValue, int.MaxValue);
            }

            rows.Add((id, quantity));
        }

        var selection = ProductBundleRules.Select(latest.ContentItemId, rows);

        if (selection.HoldsItself)
        {
            return "Nothing was changed: a bundle can't hold itself.";
        }

        if (selection.QuantityOutOfRange)
        {
            return $"Nothing was changed: each product in a bundle needs a quantity from 1 to {ProductBundleRules.MaxQuantity}.";
        }

        if (rows.Select(row => row.ContentItemId).Distinct(StringComparer.Ordinal).Count() > ProductBundlePart.MaxItems)
        {
            return $"Nothing was changed: a bundle holds at most {ProductBundlePart.MaxItems} different products.";
        }

        var (products, productError) = await LoadPickedProductsAsync(services, selection.Items.Select(item => item.Id));

        if (products is null)
        {
            return productError;
        }

        if (ProductBundleRules.FindSoldInVariants(products.Values) is { } withVariants)
        {
            return $"Nothing was changed: {withVariants.DisplayText} is sold in variants, so it can't be part of a bundle. Choose a product without variants.";
        }

        if (ProductBundleRules.FindBundle(products.Values) is { } nested)
        {
            return $"Nothing was changed: {nested.DisplayText} is a bundle itself. A bundle is made of single products.";
        }

        var (item, published, saveError) = await SaveProductAsync(services, caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<ProductBundlePart>(bundle => bundle.Items = ProductBundleRules.ToItems(selection.Items, products)));

        if (item is null)
        {
            return saveError;
        }

        return Json(new
        {
            contentItemId = item.ContentItemId,
            title = item.DisplayText,
            items = GetPart<ProductBundlePart>(item).Items.Select(entry => new { contentItemId = entry.ContentItemId, title = entry.Title, quantity = entry.Quantity }),
            published,
            message = published ? "The bundle's products were saved and published." : "The bundle's products were saved in a draft; they apply once the bundle is published.",
        });
    }
}
