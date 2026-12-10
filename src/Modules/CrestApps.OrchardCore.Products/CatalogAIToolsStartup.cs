using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Products.AI;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Feeds;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Products;

/// <summary>
/// Registers the catalog AI tools that read and change a product as its editor does (issue #1412, M3) when the Products
/// and AI Agent features are on: <c>getProduct</c>, <c>saveProduct</c>, <c>setProductStatus</c>, <c>saveProductPlans</c>,
/// <c>setProductPriceTiers</c> and <c>setProductAddOns</c>. Each needs <c>EditContent</c> on the product (and
/// <c>PublishContent</c> to publish, <c>DeleteContent</c> to delete); saving a product and changing its status ask for
/// approval. The generic content tool leaves the Product, Product Price and Product Variants parts to these tools, because
/// their editors check what a raw change of the content item skips.
/// </summary>
[Feature(ProductConstants.Feature.ModuleId)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class CatalogAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CatalogAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CatalogAIToolsStartup(IStringLocalizer<CatalogAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetProductTool>(GetProductTool.TheName)
            .WithTitle(S["Get Product"])
            .WithDescription(S["Reads one product the way its editor shows it: title, description, images, SKU, prices and currency, sale dates, external link, purchasable, featured and position, buying limits, volume and role discounts, add-ons, price options, bundle items, grouped products, upsells and cross-sells, options and variants, and feed details. It shows the latest version, draft included."])
            .WithCategory(S["Products"])
            .Selectable();

        services.AddCoreAITool<SaveProductTool>(SaveProductTool.TheName)
            .WithTitle(S["Save Product"])
            .WithDescription(S["Creates a product of a product type, or changes one: title, description, images from the media library, SKU, price and currency, compare-at price, external link and its button text, purchasable, featured and position, with the product editor's checks. Fields left out keep their values; publishes the change unless asked to save a draft."])
            .WithCategory(S["Products"])
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<SetProductStatusTool>(SetProductStatusTool.TheName)
            .WithTitle(S["Set Product Status"])
            .WithDescription(S["Publishes a product, takes it off sale by unpublishing it, or deletes it with all its versions."])
            .WithCategory(S["Products"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<SaveProductPlansTool>(SaveProductPlansTool.TheName)
            .WithTitle(S["Save Product Plans"])
            .WithDescription(S["Changes subscription billing defaults or replaces a product's price options, including one-time and recurring prices with interval, trial days, setup fee, billing cycles, custom amount, quantity, default and active flags and offer dates, with the price editor's checks. A price keeps its id, which agreements name; publishes the change unless asked to save a draft."])
            .WithCategory(S["Products"])
            .Selectable();

        services.AddCoreAITool<SetProductPriceTiersTool>(SetProductPriceTiersTool.TheName)
            .WithTitle(S["Set Product Price Tiers"])
            .WithDescription(S["Sets a product's volume discounts (from a quantity on, a percentage off), its discounts by role, and the fewest, most and pack size a cart can hold of it, with the product editor's checks. Publishes the change unless asked to save a draft."])
            .WithCategory(S["Products"])
            .Selectable();

        services.AddCoreAITool<SetProductAddOnsTool>(SetProductAddOnsTool.TheName)
            .WithTitle(S["Set Product Add-Ons"])
            .WithDescription(S["Sets a product's add-ons, such as gift wrap or engraving: label, kind, price, price basis and required. An add-on keeps its id, so carts holding it still match; publishes the change unless asked to save a draft."])
            .WithCategory(S["Products"])
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(ProductPart),
            "the product editor checks its prices against the sale, its currency, buying limits, discounts, add-ons and external link",
            SaveProductTool.TheName,
            UpdateProductPricingTool.TheName,
            SetProductPriceTiersTool.TheName,
            SetProductAddOnsTool.TheName);

        services.AddAIContentPartGuard(
            nameof(ProductPricePart),
            "the price editor keeps each price's id, which agreements and payment gateways name, and checks its schedule, amounts and default",
            SaveProductPlansTool.TheName);

        services.AddAIContentPartGuard(
            nameof(ProductVariantsPart),
            "the variant editor makes the variants from the options and keeps their ids, which stock and orders point at",
            SaveProductVariantsTool.TheName);
    }
}

/// <summary>
/// Registers <c>setProductBundleItems</c> when the Product Bundles and AI Agent features are on. It needs
/// <c>EditContent</c> on the bundle, and publishes the change unless asked to save a draft. The generic content tool leaves a bundle's
/// items to it.
/// </summary>
[Feature(ProductConstants.Feature.Bundles)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ProductBundlesAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductBundlesAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProductBundlesAIToolsStartup(IStringLocalizer<ProductBundlesAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetProductBundleItemsTool>(SetProductBundleItemsTool.TheName)
            .WithTitle(S["Set Product Bundle Items"])
            .WithDescription(S["Sets the products a bundle is made of and how many of each, with the bundle editor's checks: 1 to 100 of each, at most 10 products, none sold in variants, no bundle inside a bundle. Publishes the change unless asked to save a draft."])
            .WithCategory(S["Products"])
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(ProductBundlePart),
            "the bundle editor refuses products sold in variants, bundles inside a bundle and the bundle itself",
            SetProductBundleItemsTool.TheName);
    }
}

/// <summary>
/// Registers <c>setGroupedProducts</c> when the Grouped Products and AI Agent features are on. It needs
/// <c>EditContent</c> on the product, and publishes the change unless asked to save a draft. The generic content tool leaves a group's
/// products to it.
/// </summary>
[Feature(ProductConstants.Feature.Grouped)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class GroupedProductsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="GroupedProductsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public GroupedProductsAIToolsStartup(IStringLocalizer<GroupedProductsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetGroupedProductsTool>(SetGroupedProductsTool.TheName)
            .WithTitle(S["Set Grouped Products"])
            .WithDescription(S["Sets the products a grouped product shows together on its page, for shoppers to buy in the quantities they choose. Publishes the change unless asked to save a draft."])
            .WithCategory(S["Products"])
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(ProductGroupPart),
            "the grouped products picker keeps only products, each once, and never the group itself",
            SetGroupedProductsTool.TheName);
    }
}

/// <summary>
/// Registers <c>setProductRecommendations</c> when the Product Recommendations and AI Agent features are on. It needs
/// <c>EditContent</c> on the product, and publishes the change unless asked to save a draft. The generic content tool leaves a
/// product's upsells and cross-sells to it.
/// </summary>
[Feature(ProductConstants.Feature.Recommendations)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ProductRecommendationsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductRecommendationsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProductRecommendationsAIToolsStartup(IStringLocalizer<ProductRecommendationsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetProductRecommendationsTool>(SetProductRecommendationsTool.TheName)
            .WithTitle(S["Set Product Recommendations"])
            .WithDescription(S["Sets a product's upsells (You may also like on its page) and cross-sells (offered in the cart), at most 12 each. Publishes the change unless asked to save a draft."])
            .WithCategory(S["Products"])
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(ProductRecommendationsPart),
            "the recommendation pickers keep only products, each once, and never the product itself",
            SetProductRecommendationsTool.TheName);
    }
}

/// <summary>
/// Leaves a product's feed details to <c>setProductFeedDetails</c> when the Product Feeds and AI Agent features are on:
/// the generic content tool does not change the Product feed part, whose card checks the GTIN's check digit.
/// </summary>
[Feature(ProductConstants.Feature.Feeds)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ProductFeedPartGuardStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddAIContentPartGuard(
            nameof(ProductFeedPart),
            "the product's Feed card checks the GTIN's check digit and stores the feed choices as the feeds read them",
            SetProductFeedDetailsTool.TheName);
}
