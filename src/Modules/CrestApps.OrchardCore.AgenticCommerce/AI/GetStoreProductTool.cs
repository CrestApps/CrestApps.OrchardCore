using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Endpoints;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using CrestApps.OrchardCore.Products.Core.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AgenticCommerce.AI;

/// <summary>
/// Returns one of the store's products for the site's AI assistant.
/// </summary>
public sealed class GetStoreProductTool : AgentCommerceToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "getStoreProduct";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The product's id, or one of its variants' item ids." }
          },
          "required": ["id"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Returns one of the store's products with its description, photos and variants, each with its item id, price and availability, and the price options and add-ons addToStoreCart can be given.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var id = Read(arguments, "id");

        if (id is null)
        {
            return "Give the product's id.";
        }

        var services = arguments.Services;
        var contentItemId = (await services.GetRequiredService<IAgentItemResolver>().ResolveAsync(id, cancellationToken))?.ContentItemId ?? id;
        var products = await services.GetRequiredService<UcpCatalog>().WriteAsync([contentItemId], currency: null, cancellationToken);

        if (products.Count == 0)
        {
            return "There is no such product.";
        }

        var product = products[0].AsObject();

        await AddChoicesAsync(services, contentItemId, product);

        return product.ToJsonString(JsonOptions);
    }

    // What addToStoreCart can be given besides the item: the product's other one-time price options and its add-ons.
    private static async Task AddChoicesAsync(IServiceProvider services, string contentItemId, JsonObject product)
    {
        if (services.GetService<IContentManager>() is not { } contentManager || await contentManager.GetAsync(contentItemId) is not { } contentItem)
        {
            return;
        }

        var utcNow = services.GetRequiredService<IClock>().UtcNow;

        // A recurring price is signed up for on its own and a price that asks for an amount isn't added to the cart,
        // so only the one-time prices the cart takes are offered.
        List<ProductPrice> prices = contentItem.TryGet<ProductPricePart>(out var pricePart)
            ? [.. (pricePart.Prices ?? []).Where(price => price.Kind == PriceKind.OneTime && !price.AllowCustomAmount && price.IsAvailable(utcNow))]
            : [];

        if (prices.Count > 1)
        {
            product["price_options"] = new JsonArray([.. prices.Select(price => (JsonNode)new JsonObject
            {
                ["price_id"] = price.PriceId,
                ["name"] = price.Name,
                ["price"] = new JsonObject { ["amount"] = AgentJson.ToMinor(price.Amount, price.Currency), ["currency"] = price.Currency?.ToUpperInvariant() },
                ["is_default"] = price.IsDefault,
            })]);
        }

        if (contentItem.TryGet<ProductPart>(out var productPart) && productPart.AddOns is { Count: > 0 } addOns)
        {
            product["add_ons"] = new JsonArray([.. addOns.Select(addOn => (JsonNode)new JsonObject
            {
                ["add_on_id"] = addOn.AddOnId,
                ["label"] = addOn.Label,
                ["kind"] = addOn.Kind == ProductAddOnKind.Checkbox ? "checkbox" : "text",
                ["price"] = addOn.Price,
                ["price_basis"] = addOn.PriceBasis switch
                {
                    ProductAddOnPriceBasis.PerPerson => "per_person",
                    ProductAddOnPriceBasis.PercentOfPrice => "percent_of_price",
                    _ => "per_unit",
                },
                ["required"] = addOn.Required,
            })]);
        }
    }
}
