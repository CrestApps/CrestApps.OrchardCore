using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Products.AI;
using CrestApps.OrchardCore.Products.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Products;

/// <summary>
/// Adds the Catalog Agent while the Products and AI features are on: it creates, reads, publishes and deletes products and
/// changes everything their editor holds, through the product tools of Products and of the modules that add parts to a
/// product (markets, shipping, stock, downloads, memberships). Tools of features that are off are skipped. The store setup
/// tools are on store-setup-agent, the feeds on sales-channels-agent, and vendors, reviews and classifieds on
/// marketplace-agent.
/// </summary>
[Feature(ProductConstants.Feature.ModuleId)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "catalog-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Catalog Agent"];
            agent.Description = S["Works with the store's catalog: finds, reads, creates, publishes, unpublishes and deletes products, and changes their details, images, prices and sales, variants, price plans, discounts and buying limits, add-ons, bundles, grouped products, upsells and cross-sells, markets, shipping details, stock tracking, download limits and membership roles. Hand it any job about products. Pass the product names, SKUs or ids, the values to set, and whether to publish."];
            agent.Instructions = """
                You work with the store's products.
                - Find a product with listProducts and use its content item id. Read it with getProduct before you change it, so lists you replace keep what should stay.
                - saveProduct creates a product of a product type (contentType) or changes its title, description, images (media library paths), SKU, price, currency, compare-at price, external link, purchasable, featured and position. setProductStatus publishes it, unpublishes it (takes it off sale) or deletes it.
                - updateProductPricing changes prices and schedules sales; saveProductVariants sets options and variants; saveProductPlans sets the price options (one-time and recurring plans); setProductPriceTiers sets volume and role discounts and the least, most and pack size a cart holds; setProductAddOns sets add-ons such as gift wrap.
                - setProductBundleItems sets the products in a bundle, setGroupedProducts the products a grouped product shows, setProductRecommendations its upsells and cross-sells, and setProductMarkets the markets it is not sold in.
                - setProductShippingDetails sets weight, dimensions and shipping class, setProductStockTracking stock counting, backorders and the release date, setProductDownloadLimits a digital product's download limits, and setProductMembership the roles and days a membership grants.
                - updateProductPricing and saveProductVariants save a draft unless the job says to publish; every other change is published unless the job asks for a draft. A list you give replaces the old one.
                """;

            agent.AddTools(
                ListProductsTool.TheName,
                GetProductTool.TheName,
                SaveProductTool.TheName,
                SetProductStatusTool.TheName,
                SaveProductVariantsTool.TheName,
                UpdateProductPricingTool.TheName,
                SaveProductPlansTool.TheName,
                SetProductPriceTiersTool.TheName,
                SetProductAddOnsTool.TheName,
                SetProductBundleItemsTool.TheName,
                SetGroupedProductsTool.TheName,
                SetProductRecommendationsTool.TheName,
                "setProductMarkets",
                "setProductShippingDetails",
                "setProductStockTracking",
                "setProductDownloadLimits",
                "setProductMembership");
        });
    }
}
