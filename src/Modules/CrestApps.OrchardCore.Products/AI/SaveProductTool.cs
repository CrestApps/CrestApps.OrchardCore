using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Products.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Media;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Products.AI;

/// <summary>
/// Creates a product of a product type, or changes one, as its editor does: the title (Title part), the description (HTML
/// body, sanitized as its editor sanitizes it, or Markdown body), the images (the type's first media field, from the media
/// library), and the Product part's SKU, price and currency, compare-at price, external link and its button text,
/// purchasable (on a type that sells per item), featured and position. The price rules are the editor's
/// (<see cref="ProductPricingRules"/>, every amount at its currency's scale), the currency must be one of the store's, and
/// the external link is checked by <see cref="ProductPartRules"/>. A new product is created as the Create page does
/// (<see cref="ProductChangeService.CreateAsync"/>: owned by the caller, <c>EditContent</c> on it); a change needs
/// <c>EditContent</c> on the product and publishes the change (<c>PublishContent</c>) unless asked to save a draft. It asks for approval.
/// </summary>
internal sealed class SaveProductTool : ProductsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveProduct";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The product to change, by its content item id from listProducts. Leave it out to create a product." },
            "contentType": { "type": "string", "description": "To create a product: its product type, such as Product (a content type with the Product part)." },
            "title": { "type": "string", "description": "The product's name." },
            "description": { "type": ["string", "null"], "description": "The product's description: HTML when the type's description is HTML (it is sanitized as its editor does), Markdown when it is Markdown. null clears it." },
            "images": { "type": "array", "items": { "type": "string" }, "description": "The product's images, by their media library paths, in order; the first is the main image. The list replaces the old one; an empty list removes them. Upload new images to the media library first." },
            "sku": { "type": ["string", "null"], "description": "The stock-keeping unit. null clears it." },
            "price": { "type": ["number", "null"], "description": "The price, in the product's currency. null clears it, which only a product that is not sold and does not show its price allows." },
            "currency": { "type": ["string", "null"], "description": "The three-letter code of one of the store's currencies, such as USD. null uses the type's default currency." },
            "compareAtPrice": { "type": ["number", "null"], "description": "The price shown struck through next to the price. null clears it." },
            "externalUrl": { "type": ["string", "null"], "description": "A full https address where the product is bought instead, such as a partner's store; the product then links there instead of offering Add to cart. null clears it." },
            "externalButtonText": { "type": ["string", "null"], "description": "The label of the link to the external address; null for Buy now." },
            "purchasable": { "type": "boolean", "description": "Whether the product can be bought online; only on a type that decides it per product." },
            "featured": { "type": "boolean", "description": "Whether the product is featured, so listings can show it first." },
            "position": { "type": ["integer", "null"], "description": "The product's place in the store's own order: smaller comes first. null for none." },
            "publish": { "type": "boolean", "description": "{{ProductChangeService.PublishDescription}} A new product is published unless publish is false." }
          },
          "additionalProperties": false
        }
        """);

    private static readonly string[] _fields =
    [
        "title", "description", "images", "sku", "price", "currency", "compareAtPrice", "externalUrl", "externalButtonText", "purchasable", "featured", "position",
    ];

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates a product of a product type, or changes one: title, description, images (media library paths), SKU, price and currency, compare-at price, external link and its button text, purchasable, featured and position, with the product editor's checks. Fields left out keep their values. Publishes the change unless asked to save a draft. Use updateProductPricing for sale prices and dates, and the other product tools for variants, plans, discounts, add-ons, bundles and related products.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var contentItemId = ReadString(arguments, "contentItemId");
        ContentItem latest = null;
        ContentTypeDefinition type;

        if (contentItemId is not null)
        {
            (latest, type, var error) = await LoadProductAsync(services, contentItemId);

            if (latest is null)
            {
                return error;
            }

            if (!await IsAuthorizedAsync(services, caller, CommonPermissions.EditContent, latest))
            {
                return NotAllowedMessage;
            }

            if (Has(arguments, "contentType") && !string.Equals(ReadString(arguments, "contentType"), latest.ContentType, StringComparison.Ordinal))
            {
                return $"Nothing was changed: a product's type can't be changed; '{latest.DisplayText}' is a {latest.ContentType}.";
            }

            if (!_fields.Any(field => Has(arguments, field)))
            {
                return "Nothing was changed: give at least one field to change.";
            }
        }
        else
        {
            var typeName = ReadString(arguments, "contentType");
            type = typeName is null ? null : await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(typeName);

            if (!ProductChangeService.HasPart(type, nameof(ProductPart)))
            {
                var types = (await services.GetRequiredService<IContentDefinitionManager>().ListTypeDefinitionsAsync())
                    .Where(definition => ProductChangeService.HasPart(definition, nameof(ProductPart)))
                    .Select(definition => definition.Name)
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                return types.Length == 0
                    ? "Nothing was created: the site has no product type (a content type with the Product part). Add one first."
                    : $"Nothing was created: give contentItemId to change a product, or contentType to create one of a product type: {string.Join(", ", types)}.";
            }
        }

        var stored = GetPart<ProductPart>(latest) ?? new ProductPart();
        var settings = GetProductSettings(type);
        var change = await ReadChangeAsync(arguments, services, latest, type, stored, settings);

        if (change.Error is not null)
        {
            return change.Error;
        }

        var publish = ReadBool(arguments, "publish") != false;

        void Alter(ContentItem item)
        {
            if (change.TitlePart is not null)
            {
                ProductContentFields.WriteText(item, change.TitlePart, "Title", change.Title);
                item.DisplayText = change.Title;
            }

            if (change.Description is not null)
            {
                ProductContentFields.WriteText(item, change.Description.PartName, change.Description.Property, change.DescriptionText);
            }

            if (change.Images is not null)
            {
                ProductContentFields.WriteImages(item, change.ImagesField, change.Images);
            }

            item.Alter<ProductPart>(part =>
            {
                part.Sku = change.Part.Sku;
                part.Price = change.Part.Price;
                part.Currency = change.Part.Currency;
                part.CompareAtPrice = change.Part.CompareAtPrice;
                part.IsPurchasable = change.Part.IsPurchasable;
                part.Featured = change.Part.Featured;
                part.Position = change.Part.Position;
                ProductPartRules.ApplyExternalLink(part, change.Part.ExternalUrl, change.Part.ExternalButtonText);
            });
        }

        var changes = ProductChangeService.From(services);
        var (saved, published, saveError) = latest is null
            ? await changes.CreateAsync(caller, type, publish, Alter)
            : await changes.SaveAsync(caller, latest, publish, Alter);

        if (saved is null)
        {
            return saveError;
        }

        var part = GetPart<ProductPart>(saved) ?? new ProductPart();

        return Json(new
        {
            contentItemId = saved.ContentItemId,
            contentType = saved.ContentType,
            title = saved.DisplayText,
            sku = part.Sku,
            price = part.Price,
            currency = GetCurrency(part, type),
            compareAtPrice = part.CompareAtPrice,
            externalUrl = part.ExternalUrl,
            externalButtonText = part.ExternalButtonText,
            purchasable = settings?.SalesMode == ProductSalesMode.PerItem ? part.IsPurchasable : (bool?)null,
            featured = part.Featured,
            position = part.Position,
            images = change.Images,
            created = latest is null,
            published,
            message = saveError ?? (latest is null
                ? (published ? "The product was created and published." : "The product was created as a draft; it shows in the shop once it is published.")
                : (published ? "The product was saved and published." : "The changes were saved in a draft; they show in the shop once the product is published.")),
        });
    }

    // Reads and checks every field given, merged onto the stored product, so nothing is saved unless all of it is valid.
    private static async Task<ProductChange> ReadChangeAsync(
        AIFunctionArguments arguments,
        IServiceProvider services,
        ContentItem latest,
        ContentTypeDefinition type,
        ProductPart stored,
        ProductPartSettings settings)
    {
        var change = new ProductChange
        {
            Part = new ProductPart
            {
                Sku = stored.Sku,
                Price = stored.Price,
                Currency = stored.Currency,
                CompareAtPrice = stored.CompareAtPrice,
                SalePrice = stored.SalePrice,
                SaleStartsUtc = stored.SaleStartsUtc,
                SaleEndsUtc = stored.SaleEndsUtc,
                ExternalUrl = stored.ExternalUrl,
                ExternalButtonText = stored.ExternalButtonText,
                IsPurchasable = stored.IsPurchasable,
                PriceDisplay = stored.PriceDisplay,
                Featured = stored.Featured,
                Position = stored.Position,
            },
        };

        if (ReadTitle(arguments, latest, type, change) is { } titleError)
        {
            return change.Fail(titleError);
        }

        if (Has(arguments, "description"))
        {
            change.Description = ProductContentFields.FindDescription(type);

            if (change.Description is null)
            {
                return change.Fail($"Nothing was changed: the product type '{type.Name}' has no description (an HTML or Markdown body part). Leave description out.");
            }

            var text = ReadJson(arguments, "description") is { } element && element.ValueKind == JsonValueKind.String ? element.GetString() : null;

            change.DescriptionText = change.Description.IsHtml && change.Description.Sanitize && !string.IsNullOrEmpty(text) && services.GetService<IHtmlSanitizerService>() is { } sanitizer
                ? sanitizer.Sanitize(text)
                : text;
        }

        if (Has(arguments, "images") && await ReadImagesAsync(arguments, services, type, change) is { } imagesError)
        {
            return change.Fail(imagesError);
        }

        if (Has(arguments, "sku"))
        {
            change.Part.Sku = ReadString(arguments, "sku");
        }

        if (Has(arguments, "currency"))
        {
            var code = ProductPricingRules.NormalizeCurrencyCode(ReadString(arguments, "currency"));

            if (code is not null && await services.GetRequiredService<IProductCurrencyProvider>().FindByCodeAsync(code) is null)
            {
                return change.Fail($"Nothing was changed: '{code}' is not one of the store's currencies. Use listRecords with the currency kind to see them, or add it first.");
            }

            change.Part.Currency = code;
        }

        var currency = GetCurrency(change.Part, type);

        foreach (var field in new[] { "price", "compareAtPrice" }.Where(field => Has(arguments, field)))
        {
            decimal? amount = null;

            if (ReadJson(arguments, field) is { } element)
            {
                if (!TryReadDecimal(element, out var value))
                {
                    return change.Fail($"Nothing was changed: {field} must be a number, such as 19.99.");
                }

                amount = value;
            }

            if (CheckAmount(field, amount, currency) is { } amountError)
            {
                return change.Fail(amountError);
            }

            if (field == "price")
            {
                change.Part.Price = amount;
            }
            else
            {
                change.Part.CompareAtPrice = amount;
            }
        }

        if (Has(arguments, "externalUrl"))
        {
            var url = ReadString(arguments, "externalUrl");

            if (!ProductPartRules.IsExternalUrlValid(url))
            {
                return change.Fail("Nothing was changed: enter the external link as a full web address, starting with https://.");
            }

            change.Part.ExternalUrl = url;
        }

        if (Has(arguments, "externalButtonText"))
        {
            change.Part.ExternalButtonText = ReadString(arguments, "externalButtonText");
        }

        if (Has(arguments, "purchasable"))
        {
            if (settings?.SalesMode != ProductSalesMode.PerItem)
            {
                return change.Fail($"Nothing was changed: the product type '{type.Name}' decides for all its products whether they can be bought, so purchasable can't be set on one product. Leave it out.");
            }

            change.Part.IsPurchasable = ReadBool(arguments, "purchasable") ?? change.Part.IsPurchasable;
        }

        if (Has(arguments, "featured"))
        {
            change.Part.Featured = ReadBool(arguments, "featured") ?? change.Part.Featured;
        }

        if (Has(arguments, "position"))
        {
            if (ReadJson(arguments, "position") is not null && ReadInt(arguments, "position") is null)
            {
                return change.Fail("Nothing was changed: position must be a whole number, or null for none.");
            }

            change.Part.Position = ReadInt(arguments, "position");
        }

        // The editor's price rules, on the product as it would be saved.
        var priceRequired = change.Part.RequiresPrice(settings) && !(latest is not null && HasGroupedProducts(latest));
        var problems = ProductPricingRules.Check(change.Part.Price, priceRequired, change.Part.CompareAtPrice, change.Part.SalePrice, change.Part.SaleStartsUtc, change.Part.SaleEndsUtc);

        return problems.Count > 0 ? change.Fail(DescribePriceProblems(problems, change.Part.Price)) : change;
    }

    private static string ReadTitle(AIFunctionArguments arguments, ContentItem latest, ContentTypeDefinition type, ProductChange change)
    {
        var title = ProductContentFields.FindTitle(type);

        if (!Has(arguments, "title"))
        {
            // A new product of a type whose title is typed in needs one, as on the Create page.
            return latest is null && title is { IsEditable: true }
                ? "Nothing was created: give the product's title."
                : null;
        }

        if (title is null)
        {
            return $"Nothing was changed: the product type '{type.Name}' has no Title part, so its products have no title to set. Leave title out.";
        }

        if (!title.IsEditable)
        {
            return $"Nothing was changed: the title of a '{type.Name}' product is made from a pattern, so it can't be typed in. Leave title out.";
        }

        var text = ReadString(arguments, "title");

        if (text is null && title.IsRequired)
        {
            return "Nothing was changed: the product's title can't be empty.";
        }

        change.TitlePart = title.PartName;
        change.Title = text;

        return null;
    }

    private static async Task<string> ReadImagesAsync(AIFunctionArguments arguments, IServiceProvider services, ContentTypeDefinition type, ProductChange change)
    {
        change.ImagesField = ProductContentFields.FindImages(type);

        if (change.ImagesField is null)
        {
            return $"Nothing was changed: the product type '{type.Name}' has no images field (a media field). Leave images out.";
        }

        if (ReadTextList(arguments, "images", out var paths) is { } listError)
        {
            return listError;
        }

        paths = [.. paths.Select(path => path.TrimStart('/')).Distinct(StringComparer.Ordinal)];

        if (!change.ImagesField.Multiple && paths.Count > 1)
        {
            return $"Nothing was changed: a '{type.Name}' product has one image; give one path.";
        }

        if (change.ImagesField.Required && paths.Count == 0)
        {
            return $"Nothing was changed: a '{type.Name}' product needs an image.";
        }

        if (services.GetService<IMediaFileStore>() is { } media)
        {
            foreach (var path in paths)
            {
                if (await media.GetFileInfoAsync(path) is null)
                {
                    return $"Nothing was changed: the media library has no file '{path}'. Upload the image first, then give its path.";
                }
            }
        }

        change.Images = paths;

        return null;
    }

    private sealed class ProductChange
    {
        public ProductPart Part { get; init; }

        public string TitlePart { get; set; }

        public string Title { get; set; }

        public ProductDescriptionField Description { get; set; }

        public string DescriptionText { get; set; }

        public ProductImagesField ImagesField { get; set; }

        public List<string> Images { get; set; }

        public string Error { get; private set; }

        public ProductChange Fail(string error)
        {
            Error = error;

            return this;
        }
    }
}
