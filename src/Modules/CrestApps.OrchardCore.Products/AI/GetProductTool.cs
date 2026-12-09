using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Products.Feeds;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Products.AI;

/// <summary>
/// Reads one product the way its editor shows it: its title, description and images, its Product part fields (SKU,
/// prices, currency, sale, external link, buying limits, volume and role discounts, add-ons, featured and position), its
/// price options (Product Price part), bundle items, grouped products, upsells and cross-sells, options and variants, and
/// its feed details. It reads the latest version, as the editor does, so it needs <c>EditContent</c> on the product. Sale
/// and price option dates are in the site's time zone. Results are built from an explicit list of fields.
/// </summary>
internal sealed class GetProductTool : ProductsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getProduct";

    /// <summary>
    /// The most variants the result lists.
    /// </summary>
    public const int MaxVariants = 100;

    /// <summary>
    /// The most characters of the description the result holds.
    /// </summary>
    public const int MaxDescriptionLength = 4000;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The product's content item id, from listProducts."
        }
      },
      "required": ["contentItemId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads one product the way its editor shows it: title, description, images, SKU, price and currency, compare-at and sale prices with the sale's dates, external link, purchasable, featured and position, the buying limits (least, most, pack size), volume and role discounts, add-ons, price options (plans), bundle items, grouped products, upsells and cross-sells, options and variants, and feed details. It shows the latest version, draft included, and says whether it is published.";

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

        var published = latest.Published ? latest : await services.GetRequiredService<IContentManager>().GetAsync(latest.ContentItemId, VersionOptions.Published);
        var product = GetPart<ProductPart>(latest) ?? new ProductPart();
        var settings = GetProductSettings(type);
        var currency = GetCurrency(product, type);
        var description = ProductContentFields.FindDescription(type);
        var images = ProductContentFields.FindImages(type);
        var text = description is null ? null : ProductContentFields.ReadText(latest, description.PartName, description.Property);
        var variants = GetPart<ProductVariantsPart>(latest);
        var bundle = GetPart<ProductBundlePart>(latest);
        var group = GetPart<ProductGroupPart>(latest);
        var recommendations = GetPart<ProductRecommendationsPart>(latest);
        var feed = GetPart<ProductFeedPart>(latest);

        return Json(new
        {
            contentItemId = latest.ContentItemId,
            contentType = latest.ContentType,
            title = latest.DisplayText,
            published = published is not null,
            hasUnpublishedChanges = published is not null && published.ContentItemVersionId != latest.ContentItemVersionId,
            description = text is { Length: > MaxDescriptionLength } ? text[..MaxDescriptionLength] : text,
            descriptionTruncated = text is { Length: > MaxDescriptionLength } ? true : (bool?)null,
            descriptionFormat = description is null ? null : (description.IsHtml ? "html" : "markdown"),
            images = images is null ? null : ProductContentFields.ReadImages(latest, images),
            sku = product.Sku,
            price = product.Price,
            currency,
            compareAtPrice = product.CompareAtPrice,
            salePrice = product.SalePrice,
            saleStarts = await LocalTimeAsync(services, product.SaleStartsUtc),
            saleEnds = await LocalTimeAsync(services, product.SaleEndsUtc),
            externalUrl = product.ExternalUrl,
            externalButtonText = product.ExternalButtonText,
            purchasable = settings?.SalesMode == ProductSalesMode.PerItem ? product.IsPurchasable : (bool?)null,
            canBeBought = product.CanBePurchased(settings),
            priceDisplay = settings?.AllowPriceDisplayOverride == true ? product.PriceDisplay?.ToString() : null,
            featured = product.Featured,
            position = product.Position,
            minQuantity = product.MinQuantity,
            maxQuantity = product.MaxQuantity,
            quantityStep = product.QuantityStep,
            priceTiers = (product.PriceTiers ?? []).OrderBy(tier => tier.MinQuantity).Select(tier => new { minQuantity = tier.MinQuantity, percentOff = tier.PercentOff }),
            roleDiscounts = (product.RoleDiscounts ?? []).Select(entry => new { role = entry.Role, percentOff = entry.PercentOff }),
            addOns = (product.AddOns ?? []).Select(addOn => new
            {
                addOnId = addOn.AddOnId,
                label = addOn.Label,
                kind = ToCamel(addOn.Kind.ToString()),
                price = addOn.Price,
                priceBasis = ToCamel(addOn.PriceBasis.ToString()),
                required = addOn.Required,
            }),
            plans = await ReadPlansAsync(services, latest, type),
            bundleItems = bundle?.Items is { Count: > 0 } items
                ? items.Select(item => new { contentItemId = item.ContentItemId, title = item.Title, quantity = item.Quantity })
                : null,
            groupedProducts = group?.ProductIds is { Count: > 0 } grouped ? await NameProductsAsync(services, grouped) : null,
            upsells = recommendations?.UpsellIds is { Count: > 0 } upsells ? await NameProductsAsync(services, upsells) : null,
            crossSells = recommendations?.CrossSellIds is { Count: > 0 } crossSells ? await NameProductsAsync(services, crossSells) : null,
            options = variants?.Options is { Count: > 0 } options ? options.Select(option => new { name = option.Name, values = option.Values }) : null,
            variantCount = variants?.Variants?.Count ?? 0,
            variants = variants?.Variants is { Count: > 0 } all
                ? all.Take(MaxVariants).Select(variant => new
                {
                    variantId = variant.VariantId,
                    options = variant.Options,
                    sku = variant.Sku,
                    price = variant.Price,
                    compareAtPrice = variant.CompareAtPrice,
                    salePrice = variant.SalePrice,
                    imagePath = variant.ImagePath,
                    enabled = variant.Enabled,
                })
                : null,
            variantsTruncated = variants?.Variants?.Count > MaxVariants ? true : (bool?)null,
            feed = feed is null ? null : new
            {
                brand = feed.Brand,
                gtin = feed.Gtin,
                mpn = feed.Mpn,
                condition = feed.Condition,
                googleProductCategory = feed.GoogleProductCategory,
                excludeFromFeeds = feed.ExcludeFromFeeds,
                showToAgents = feed.ShowToAgents,
                agentCheckout = feed.AgentCheckout,
            },
        });
    }

    // The price options of a type with the Product Price part, with their dates in the site's time zone.
    private static async Task<List<object>> ReadPlansAsync(IServiceProvider services, ContentItem item, ContentTypeDefinition type)
    {
        if (!ProductChangeService.HasPart(type, nameof(ProductPricePart)) || GetPart<ProductPricePart>(item)?.Prices is not { Count: > 0 } prices)
        {
            return null;
        }

        var plans = new List<object>();

        foreach (var price in prices)
        {
            plans.Add(new
            {
                priceId = price.PriceId,
                name = price.Name,
                currency = price.Currency,
                amount = price.Amount,
                kind = price.Kind == PriceKind.Recurring ? "recurring" : "oneTime",
                billingDuration = price.BillingDuration,
                interval = price.Interval is { } interval ? ToCamel(interval.ToString()) : null,
                billingCycleLimit = price.BillingCycleLimit,
                startDayDelay = price.StartDayDelay,
                trialDays = price.TrialDays,
                setupFee = price.SetupFee,
                setupFeeDescription = price.SetupFeeDescription,
                allowCustomAmount = price.AllowCustomAmount,
                minimumAmount = price.MinimumAmount,
                maximumAmount = price.MaximumAmount,
                allowQuantity = price.AllowQuantity,
                maximumQuantity = price.MaximumQuantity,
                isDefault = price.IsDefault,
                isActive = price.IsActive,
                effectiveFrom = await LocalTimeAsync(services, price.EffectiveFromUtc),
                effectiveTo = await LocalTimeAsync(services, price.EffectiveToUtc),
            });
        }

        return plans;
    }
}
