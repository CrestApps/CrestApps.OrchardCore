using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Marketplace.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Marketplace;

/// <summary>
/// Adds the Marketplace Agent while the Marketplace and AI features are on: the store's vendors, which products they
/// sell, and the reviews and classified listings that come from the store's buyers and posters when those features are
/// on.
/// </summary>
[Feature(MarketplaceConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "marketplace-agent";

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
            agent.DisplayText = S["Marketplace Agent"];
            agent.Description = S["Works with the store's marketplace and what its buyers and posters publish: finds, adds and changes vendors (name, email, status, commission, country, the users who manage them), shows what the store owes a vendor, sets which vendor a product is sold for, approves, rejects and deletes product reviews, and moderates, changes and searches classified listings. Hand it any job about vendors, commissions, which vendor sells a product, product reviews or classified listings. Pass the vendor's name or id, the product names or ids, the commission and status, the review or listing, and the reason the user gave."];
            agent.Instructions = """
                You work with the store's marketplace vendors, product reviews and classified listings.
                - Vendors are the record kind vendor: find them with listRecords and getRecord, and add or change one with saveRecord (call it without values first for the fields). A vendor is never deleted; suspend it with the status Suspended. getVendor gives what the store owes a vendor.
                - Find the product with listProducts before setProductVendor; it publishes the change unless the job asks for a draft.
                - Reject a review with moderateProductReview rather than deleting it; use deleteProductReview only for spam or personal data that must be removed.
                - Approve or reject a listing with moderateClassified; change its place, expiry or featured dates with setClassifiedListing.
                - searchClassifieds finds the listings shown on the site, by words, type or near a place, as shoppers see them.
                """;

            agent.AddTools(
                GetVendorTool.TheName,
                SetProductVendorTool.TheName,
                "listRecords",
                "getRecord",
                "saveRecord",
                "listProducts",
                "listProductReviews",
                "moderateProductReview",
                "deleteProductReview",
                "listClassifieds",
                "moderateClassified",
                "setClassifiedListing",
                "searchClassifieds");
        });
    }
}
