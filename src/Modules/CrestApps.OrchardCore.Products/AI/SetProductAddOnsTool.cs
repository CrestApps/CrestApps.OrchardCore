using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Services;
using CrestApps.OrchardCore.Products.ViewModels;
using Microsoft.Extensions.AI;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Products.AI;

/// <summary>
/// Sets a product's add-ons (gift wrap, engraving...): label, kind (a text the buyer types or a box they tick), price,
/// price basis (per unit, per person, or a percentage of the price) and whether it is required, with the Product part
/// editor's rules (<see cref="ProductPartRules"/>). An add-on named by its id keeps it, so carts holding it still match.
/// Stricter than the editor: a price below zero, a percentage above 100, an amount finer than the currency's decimal places
/// and an unknown add-on id are refused. The list replaces the old one. It needs <c>EditContent</c> on the product, and
/// publishes the change unless asked to save a draft.
/// </summary>
internal sealed class SetProductAddOnsTool : ProductsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductAddOns";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts." },
            "addOns": {
              "type": "array",
              "description": "The product's add-ons, replacing the old ones; an empty list removes them. Give an add-on's addOnId (from getProduct) to change it and keep it in carts that hold it.",
              "items": {
                "type": "object",
                "properties": {
                  "addOnId": { "type": "string", "description": "The id of an add-on the product has, to change it; left out for a new add-on." },
                  "label": { "type": "string", "description": "What the buyer sees, such as Gift wrap or Engraving." },
                  "kind": { "type": "string", "enum": ["text", "checkbox"], "description": "text for something the buyer types, such as an engraving; checkbox for something they tick. Default text." },
                  "price": { "type": "number", "description": "What it costs, zero or more: an amount in the product's currency, or a percentage of the price with priceBasis percentOfPrice." },
                  "priceBasis": { "type": "string", "enum": ["perUnit", "perPerson", "percentOfPrice"], "description": "perUnit charges the price for each unit, perPerson for each person (a booking's guests), percentOfPrice a percentage of the product's price. Default perUnit." },
                  "required": { "type": "boolean", "description": "true when the buyer has to fill it in or tick it." }
                },
                "required": ["label"],
                "additionalProperties": false
              }
            },
            "publish": { "type": "boolean", "description": "{{PublishDescription}}" }
          },
          "required": ["contentItemId", "addOns"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets a product's add-ons, such as gift wrap or engraving: label, kind (text or checkbox), price, price basis (per unit, per person or percent of the price) and required. The list replaces the old one; give an add-on's id to keep it in carts that hold it. Publishes the change unless asked to save a draft.";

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

        if (ReadJson(arguments, "addOns") is not { ValueKind: JsonValueKind.Array } list || list.EnumerateArray().Any(row => row.ValueKind != JsonValueKind.Object))
        {
            return "Nothing was changed: addOns must be a list of add-ons; an empty list removes them.";
        }

        var stored = GetPart<ProductPart>(latest) ?? new ProductPart();
        var currency = GetCurrency(stored, type);
        var known = (stored.AddOns ?? []).Select(addOn => addOn.AddOnId).Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);
        var rows = new List<ProductAddOnViewModel>();

        foreach (var row in list.EnumerateArray())
        {
            var label = row.TryGetProperty("label", out var labelValue) ? ToText(labelValue) : null;

            if (label is null)
            {
                return "Nothing was changed: every add-on needs a label.";
            }

            var addOnId = row.TryGetProperty("addOnId", out var idValue) ? ToText(idValue) : null;

            if (addOnId is not null && !known.Contains(addOnId))
            {
                return $"Nothing was changed: the product has no add-on with the id '{addOnId}'. Leave addOnId out for a new add-on; getProduct lists the product's add-ons.";
            }

            var kind = row.TryGetProperty("kind", out var kindValue) ? ToText(kindValue) : null;
            var basis = row.TryGetProperty("priceBasis", out var basisValue) ? ToText(basisValue) : null;

            if (kind is not (null or "text" or "checkbox"))
            {
                return $"Nothing was changed: the kind of '{label}' must be text or checkbox.";
            }

            if (basis is not (null or "perUnit" or "perPerson" or "percentOfPrice"))
            {
                return $"Nothing was changed: the priceBasis of '{label}' must be perUnit, perPerson or percentOfPrice.";
            }

            decimal? price = null;

            if (row.TryGetProperty("price", out var priceValue) && priceValue.ValueKind != JsonValueKind.Null)
            {
                if (!TryReadDecimal(priceValue, out var amount))
                {
                    return $"Nothing was changed: the price of '{label}' must be a number.";
                }

                price = amount;
            }

            var priceBasis = basis switch
            {
                "perPerson" => ProductAddOnPriceBasis.PerPerson,
                "percentOfPrice" => ProductAddOnPriceBasis.PercentOfPrice,
                _ => ProductAddOnPriceBasis.PerUnit,
            };

            if (priceBasis == ProductAddOnPriceBasis.PercentOfPrice && price > ProductPartRules.MaxPercentOff)
            {
                return $"Nothing was changed: '{label}' costs a percentage of the price, which can't be above 100.";
            }

            if (priceBasis != ProductAddOnPriceBasis.PercentOfPrice && CheckAmount($"the price of '{label}'", price, currency) is { } amountError)
            {
                return amountError;
            }

            rows.Add(new ProductAddOnViewModel
            {
                AddOnId = addOnId,
                Label = label,
                Kind = kind == "checkbox" ? ProductAddOnKind.Checkbox : ProductAddOnKind.Text,
                Price = price,
                PriceBasis = priceBasis,
                Required = row.TryGetProperty("required", out var requiredValue) && requiredValue.ValueKind == JsonValueKind.True,
            });
        }

        if (!ProductPartRules.AreAddOnsValid(rows))
        {
            return "Nothing was changed: an add-on's price can't be less than zero.";
        }

        if (rows.Where(row => row.AddOnId is not null).GroupBy(row => row.AddOnId, StringComparer.Ordinal).Any(group => group.Count() > 1))
        {
            return "Nothing was changed: an addOnId is given twice; each add-on is listed once.";
        }

        var (item, published, saveError) = await SaveProductAsync(services, caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<ProductPart>(part => part.AddOns = ProductPartRules.NormalizeAddOns(rows, IdGenerator.GenerateId)));

        if (item is null)
        {
            return saveError;
        }

        return Json(new
        {
            contentItemId = item.ContentItemId,
            title = item.DisplayText,
            currency,
            addOns = GetPart<ProductPart>(item).AddOns.Select(addOn => new
            {
                addOnId = addOn.AddOnId,
                label = addOn.Label,
                kind = ToCamel(addOn.Kind.ToString()),
                price = addOn.Price,
                priceBasis = ToCamel(addOn.PriceBasis.ToString()),
                required = addOn.Required,
            }),
            published,
            message = published ? "The add-ons were saved and published." : "The add-ons were saved in a draft; buyers see them once the product is published.",
        });
    }
}
