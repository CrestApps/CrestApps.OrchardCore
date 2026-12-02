using CrestApps.OrchardCore.AI.Agents;
using CrestApps.OrchardCore.Products.AI;
using CrestApps.OrchardCore.Products.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Products;

/// <summary>
/// Adds the Catalog Agent while the Products and AI features are on. The tools for product feeds, AI agent feeds,
/// reviews, classifieds, vendors and the store setup guide join when their features are on.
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
            agent.Description = S["Works with the store's catalog: finds products, sets their options, variants, SKUs, prices and sales, checks the product feed for Google, Meta and TikTok and changes its access key, checks and pushes the AI agent product feed, lists the checkouts AI agents opened, approves, rejects and deletes product reviews, moderates classified listings, reads marketplace vendors, manages currencies and AI agent platforms, and runs the store setup steps. Hand it any job about products, variants, prices, sales, product feeds, product reviews, classified listings, vendors, currencies or setting up the store. Pass the product names, SKUs or ids, the prices, currencies and sale dates, and whether to publish."];
            agent.Instructions = """
                You work with the store's catalog: products, product feeds, reviews, classifieds, vendors and store setup.
                - Find the product with listProducts and use its content item id before you change its options and variants with saveProductVariants, or its prices and sale dates with updateProductPricing. Both save a draft unless the job says to publish.
                - Check a feed with getProductFeedStatus or getAgentFeedStatus before you fix it, and run pushAgentFeeds after a fix instead of waiting for the nightly push. regenerateProductFeedKey stops every feed address already given to a shopping channel; say so in your report.
                - Reject a review with moderateProductReview rather than deleting it; use deleteProductReview only for spam or personal data that must be removed.
                - Call getStoreSetupGuide before runStoreSetupStep, and run only a step that shows a quick action, with the fields it lists.
                - For currencies, AI agent platforms and vendors, use listRecords and getRecord (and saveRecord / deleteRecord) with the kind currency, agentPlatform or vendor; listRecords with no kind lists the kinds. getVendor gives what the store owes a vendor.
                """;

            agent.AddTools(
                ListProductsTool.TheName,
                SaveProductVariantsTool.TheName,
                UpdateProductPricingTool.TheName,
                GetProductFeedStatusTool.TheName,
                RegenerateProductFeedKeyTool.TheName,
                "getAgentFeedStatus",
                "pushAgentFeeds",
                "listAgentCheckouts",
                "listProductReviews",
                "moderateProductReview",
                "deleteProductReview",
                "listClassifieds",
                "moderateClassified",
                "getVendor",
                "getStoreSetupGuide",
                "runStoreSetupStep",
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");
        });
    }
}
