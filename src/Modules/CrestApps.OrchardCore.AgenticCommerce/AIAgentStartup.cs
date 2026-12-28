using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Products.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AgenticCommerce;

/// <summary>
/// Adds the Shop Agent, the storefront shopping assistant, while the Agentic Commerce and AI features and the product
/// listing and feeds are on. Its tools are safe for shoppers who aren't signed in.
/// </summary>
[Feature(AgenticCommerceConstants.Features.AgenticCommerce)]
[RequireFeatures(AIFeatureIds.Agent, ProductConstants.Feature.Listing, ProductConstants.Feature.Feeds)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "shop-agent";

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
            agent.DisplayText = S["Shop agent"];

            // Built for shoppers who are not signed in; each of its tools is still offered and checked for the caller.
            agent.Callers = AIToolCallers.Anyone;
            agent.Description = S["Works with the storefront for a shopper, who is usually not signed in: searches the store's products, shows a product with its description, photos, variants, prices and stock, adds items to the shopper's own cart, shows that cart, and starts a checkout that returns the link where the shopper pays. Hand it any shopper's request to find products, check a price or whether something is in stock, add to the cart, see the cart, or buy. Pass what the shopper is looking for, the product or variant they chose, the quantity, and their email if they gave it."];
            agent.Instructions = """
                You work with the storefront for a shopper, who is usually not signed in.
                - Find products with searchStoreProducts and read one with getStoreProduct; pass the item id of the chosen variant to addToStoreCart and startStoreCheckout.
                - When a product has several variants and the shopper hasn't chosen one, report the choices instead of picking one.
                - addToStoreCart and getStoreCart work only on this shopper's own cart; they take no cart id.
                - To buy, either add the items with addToStoreCart and give the cart page link from getStoreCart, or call startStoreCheckout with the items and give the link it returns. The shopper enters their address and pays there.
                - Never ask for card details, a password or a sign-in. The email is optional for startStoreCheckout.
                - Give products, prices and stock only as the tools return them.
                """;

            agent.AddTools(
                "searchStoreProducts",
                "getStoreProduct",
                "addToStoreCart",
                "getStoreCart",
                "startStoreCheckout");
        });
    }
}
