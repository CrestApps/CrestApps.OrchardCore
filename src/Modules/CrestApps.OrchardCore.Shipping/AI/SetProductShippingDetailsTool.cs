using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Shipping.AI;

/// <summary>
/// Sets a product's weight, size and shipping class, and the weight and size of variants that differ, as the product's
/// Shipping card does, with its rules (<see cref="ShippingPartRules"/>): weights from 0 to a million, sides from 0 to
/// 100,000, a class the store lists (or the product's current one), and a variant's own size only with its length, width
/// and height all given. Where the card silently drops a variant value it can't use, the tool refuses it. Fields left out
/// keep their values. It needs <c>EditContent</c> on the product, as the product editor, and publishes the change unless asked to save a draft (<see cref="ProductChangeService"/>).
/// </summary>
internal sealed class SetProductShippingDetailsTool : ShippingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductShippingDetails";

    private static readonly string[] _sizeNames = ["length", "width", "height"];

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts." },
            "weight": { "type": ["number", "null"], "description": "The weight of one unit in the store's weight unit (the result says which), from 0 to 1000000; null when it isn't known. Left out keeps it." },
            "length": { "type": ["number", "null"], "description": "The length of one unit, packed, in centimeters for a store weighing in kilograms and inches otherwise, from 0 to 100000; null when it isn't known. Left out keeps it." },
            "width": { "type": ["number", "null"], "description": "The width of one unit, packed, in the same unit as the length; null when it isn't known. Left out keeps it." },
            "height": { "type": ["number", "null"], "description": "The height of one unit, packed, in the same unit as the length; null when it isn't known. Left out keeps it." },
            "shippingClass": { "type": ["string", "null"], "description": "One of the store's shipping classes, such as Bulky, which shipping methods can charge extra for; null or empty for none. Left out keeps it." },
            "variants": {
              "type": "array",
              "description": "Variants that weigh or measure differently from the product. Each listed variant changes only the fields given; variants left out keep theirs.",
              "items": {
                "type": "object",
                "properties": {
                  "variantId": { "type": "string", "description": "The variant's id, from getProduct." },
                  "weight": { "type": ["number", "null"], "description": "The variant's own weight, from 0 to 1000000; null to use the product's." },
                  "length": { "type": ["number", "null"], "description": "The variant's own length; give length, width and height together (each more than 0), or all three null to use the product's size." },
                  "width": { "type": ["number", "null"], "description": "The variant's own width, with its length and height." },
                  "height": { "type": ["number", "null"], "description": "The variant's own height, with its length and width." }
                },
                "required": ["variantId"],
                "additionalProperties": false
              }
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
    public override string Description => "Sets a product's weight, size and shipping class, and the weight and size of variants that differ, with the product's Shipping card rules. Fields left out keep their values.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var products = ProductChangeService.From(services);
        var (latest, type, error) = await products.LoadAsync(ReadString(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        if (!ProductChangeService.HasPart(type, nameof(ShippingPart)))
        {
            return $"Nothing was changed: the product type '{latest.ContentType}' has no Shipping part, so its products have no weight or size. Add the part to the content type first.";
        }

        var current = latest.TryGet<ShippingPart>(out var currentPart) ? currentPart : new ShippingPart();
        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<ShippingSettings>();
        var change = new ShippingChange
        {
            Weight = current.Weight,
            Length = current.Length,
            Width = current.Width,
            Height = current.Height,
            ShippingClass = current.ShippingClass,
            VariantWeights = new Dictionary<string, decimal>(current.VariantWeights ?? [], StringComparer.Ordinal),
            VariantDimensions = new Dictionary<string, ShippingDimensions>(current.VariantDimensions ?? [], StringComparer.Ordinal),
        };

        foreach (var name in new[] { "weight", "length", "width", "height" })
        {
            if (!arguments.ContainsKey(name))
            {
                continue;
            }

            if (!TryReadDecimal(arguments, name, out var value))
            {
                return $"Nothing was changed: {name} must be a number or null.";
            }

            switch (name)
            {
                case "weight": change.Weight = value; break;
                case "length": change.Length = value; break;
                case "width": change.Width = value; break;
                default: change.Height = value; break;
            }
        }

        if (!ShippingPartRules.IsWeight(change.Weight))
        {
            return $"Nothing was changed: enter a weight from 0 to {ShippingPartRules.MaxWeight}.";
        }

        if (!ShippingPartRules.IsSize(change.Length) || !ShippingPartRules.IsSize(change.Width) || !ShippingPartRules.IsSize(change.Height))
        {
            return $"Nothing was changed: enter a length, width and height from 0 to {ShippingPartRules.MaxSize}.";
        }

        if (arguments.ContainsKey("shippingClass"))
        {
            var shippingClass = ShippingPartRules.NormalizeClass(ReadString(arguments, "shippingClass"));
            var found = ShippingPartRules.FindClass(shippingClass, settings.ShippingClasses, current.ShippingClass);

            if (shippingClass is not null && found is null)
            {
                return settings.ShippingClasses is { Count: > 0 } classes
                    ? $"Nothing was changed: '{shippingClass}' is not one of the store's shipping classes ({string.Join(", ", classes)}). They are set in the shipping settings."
                    : $"Nothing was changed: the store has no shipping classes yet, so '{shippingClass}' can't be used. They are set in the shipping settings.";
            }

            change.ShippingClass = found;
        }

        var variants = ShippingPartRules.GetVariants(latest);

        if (ApplyVariants(arguments, variants, change) is { } variantError)
        {
            return variantError;
        }

        var (item, published, saveError) = await products.SaveAsync(caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<ShippingPart>(part =>
            {
                part.Weight = change.Weight;
                part.Length = change.Length;
                part.Width = change.Width;
                part.Height = change.Height;
                part.ShippingClass = change.ShippingClass;

                // Only the variants the product has now keep values of their own, as the Shipping card does.
                var variantIds = variants.Select(variant => variant.VariantId).ToHashSet(StringComparer.Ordinal);

                part.VariantWeights = change.VariantWeights
                    .Where(pair => variantIds.Contains(pair.Key))
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                part.VariantDimensions = change.VariantDimensions
                    .Where(pair => variantIds.Contains(pair.Key) && pair.Value is not null)
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            }));

        if (item is null)
        {
            return saveError;
        }

        var saved = item.TryGet<ShippingPart>(out var savedPart) ? savedPart : new ShippingPart();

        return Json(new
        {
            contentItemId = item.ContentItemId,
            product = item.DisplayText,
            weightUnit = settings.WeightUnit == WeightUnit.Pound ? "lb" : "kg",
            sizeUnit = ShippingDimensions.GetUnit(settings.WeightUnit),
            weight = saved.Weight,
            length = saved.Length,
            width = saved.Width,
            height = saved.Height,
            shippingClass = saved.ShippingClass,
            variants = variants.Select(variant => new
            {
                variantId = variant.VariantId,
                title = variant.Title,
                weight = ShippingPartRules.GetVariantWeight(saved, variant.VariantId),
                length = ShippingPartRules.GetVariantDimensions(saved, variant.VariantId)?.Length,
                width = ShippingPartRules.GetVariantDimensions(saved, variant.VariantId)?.Width,
                height = ShippingPartRules.GetVariantDimensions(saved, variant.VariantId)?.Height,
            }).ToArray(),
            published,
            message = published
                ? "The shipping details were saved and published; shipping rates use them from now on."
                : "The shipping details were saved in a draft; shipping rates use them once the product is published.",
        });
    }

    // Changes the listed variants' own weight and size. A variant the product doesn't have, or a value the Shipping card
    // would drop, is refused rather than dropped.
    private static string ApplyVariants(AIFunctionArguments arguments, IReadOnlyList<(string VariantId, string Title)> variants, ShippingChange change)
    {
        if (ReadJson(arguments, "variants") is not { } list)
        {
            return null;
        }

        if (list.ValueKind != JsonValueKind.Array)
        {
            return "Nothing was changed: variants must be a list of variants with their variantId.";
        }

        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object ||
                !entry.TryGetProperty("variantId", out var idElement) || idElement.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(idElement.GetString()))
            {
                return "Nothing was changed: each variant needs its variantId, from getProduct.";
            }

            var variantId = idElement.GetString().Trim();

            if (!variants.Any(variant => string.Equals(variant.VariantId, variantId, StringComparison.Ordinal)))
            {
                return variants.Count == 0
                    ? "Nothing was changed: the product has no variants, so give its weight and size without variants."
                    : $"Nothing was changed: the product has no variant '{variantId}'. Its variants are: {string.Join(", ", variants.Select(variant => $"{variant.VariantId} ({variant.Title})"))}.";
            }

            if (entry.TryGetProperty("weight", out var weightElement))
            {
                if (weightElement.ValueKind == JsonValueKind.Null)
                {
                    change.VariantWeights.Remove(variantId);
                }
                else if (!TryGetDecimal(weightElement, out var weight) || !ShippingPartRules.IsVariantWeight(weight))
                {
                    return $"Nothing was changed: give variant '{variantId}' a weight from 0 to {ShippingPartRules.MaxWeight}, or null to use the product's.";
                }
                else
                {
                    change.VariantWeights[variantId] = weight;
                }
            }

            var given = _sizeNames.Where(name => entry.TryGetProperty(name, out _)).ToArray();

            if (given.Length == 0)
            {
                continue;
            }

            var sizes = _sizeNames.Select(name => entry.TryGetProperty(name, out var size) ? size : default).ToArray();

            if (given.Length == _sizeNames.Length && sizes.All(size => size.ValueKind == JsonValueKind.Null))
            {
                change.VariantDimensions.Remove(variantId);

                continue;
            }

            decimal? length = null, width = null, height = null;

            if (given.Length == _sizeNames.Length &&
                TryGetDecimal(sizes[0], out var l) && TryGetDecimal(sizes[1], out var w) && TryGetDecimal(sizes[2], out var h))
            {
                (length, width, height) = (l, w, h);
            }

            if (!ShippingPartRules.IsVariantSize(length, width, height))
            {
                return $"Nothing was changed: give variant '{variantId}' its length, width and height together, each more than 0 and at most {ShippingPartRules.MaxSize}, or all three null to use the product's size.";
            }

            change.VariantDimensions[variantId] = new ShippingDimensions
            {
                Length = length.Value,
                Width = width.Value,
                Height = height.Value,
            };
        }

        return null;
    }

    private static bool TryGetDecimal(JsonElement element, out decimal value)
    {
        value = 0;

        return (element.ValueKind == JsonValueKind.Number && element.TryGetDecimal(out value)) ||
            (element.ValueKind == JsonValueKind.String && decimal.TryParse(element.GetString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out value));
    }

    private sealed class ShippingChange
    {
        public decimal? Weight { get; set; }

        public decimal? Length { get; set; }

        public decimal? Width { get; set; }

        public decimal? Height { get; set; }

        public string ShippingClass { get; set; }

        public Dictionary<string, decimal> VariantWeights { get; init; }

        public Dictionary<string, ShippingDimensions> VariantDimensions { get; init; }
    }
}
