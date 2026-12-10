using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Products.Core.Feeds;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Products.Feeds;
using Microsoft.Extensions.AI;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Products.AI;

/// <summary>
/// Sets a product's feed details (the product's Feed card): brand, GTIN, MPN, condition, Google product category, whether it
/// is left out of the shopping feeds, and whether AI agents may show it and check it out. The values are stored as the card
/// stores them (<see cref="ProductFeedPartDisplayDriver.Apply"/>) and a GTIN must have a valid check digit, as on the card.
/// It needs <c>EditContent</c> on the product, and publishes the change unless asked to save a draft.
/// </summary>
internal sealed class SetProductFeedDetailsTool : ProductsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductFeedDetails";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts." },
            "brand": { "type": "string", "description": "The brand; empty clears it." },
            "gtin": { "type": "string", "description": "The barcode number (GTIN) of 8, 12, 13 or 14 digits with its check digit; empty clears it." },
            "mpn": { "type": "string", "description": "The manufacturer part number; empty clears it." },
            "condition": { "type": "string", "enum": ["new", "refurbished", "used", ""], "description": "The condition; empty for none." },
            "googleProductCategory": { "type": "string", "description": "Google's product category, its id or its path; empty clears it." },
            "excludeFromFeeds": { "type": "boolean", "description": "true to leave the product out of every shopping feed." },
            "showToAgents": { "type": "string", "enum": ["yes", "no", "default"], "description": "Whether AI agents (the agent product feed) may show the product; default follows the site's setting." },
            "agentCheckout": { "type": "string", "enum": ["yes", "no", "default"], "description": "Whether AI agents may check the product out for a buyer; default follows the site's setting." },
            "publish": { "type": "boolean", "description": "{{ProductChangeService.PublishDescription}}" }
          },
          "required": ["contentItemId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets a product's feed details: brand, GTIN, MPN, condition, Google product category, whether it is left out of the shopping feeds, and whether AI agents may show it and check it out.";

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

        if (!ProductChangeService.HasPart(type, nameof(ProductFeedPart)))
        {
            return $"Nothing was changed: the product type '{latest.ContentType}' has no Product feed part, so its products have no feed details. Add the part to the content type first.";
        }

        var current = GetPart<ProductFeedPart>(latest) ?? new ProductFeedPart();
        var model = new ProductFeedPartViewModel
        {
            Brand = Has(arguments, "brand") ? ReadString(arguments, "brand") : current.Brand,
            Gtin = Has(arguments, "gtin") ? ReadString(arguments, "gtin") : current.Gtin,
            Mpn = Has(arguments, "mpn") ? ReadString(arguments, "mpn") : current.Mpn,
            Condition = Has(arguments, "condition") ? ReadString(arguments, "condition") : current.Condition,
            GoogleProductCategory = Has(arguments, "googleProductCategory") ? ReadString(arguments, "googleProductCategory") : current.GoogleProductCategory,
            ExcludeFromFeeds = ReadBool(arguments, "excludeFromFeeds") ?? current.ExcludeFromFeeds,
            ShowToAgents = ReadChoice(arguments, "showToAgents", current.ShowToAgents),
            AgentCheckout = ReadChoice(arguments, "agentCheckout", current.AgentCheckout),
        };

        if (model.Condition is not (null or "new" or "refurbished" or "used"))
        {
            return "Nothing was changed: condition must be new, refurbished, used or empty.";
        }

        if (!string.IsNullOrWhiteSpace(model.Gtin) && !ProductFeedValidator.IsValidGtin(model.Gtin))
        {
            return "Nothing was changed: enter a GTIN of 8, 12, 13 or 14 digits with its check digit, such as the barcode's number.";
        }

        var (item, published, saveError) = await SaveProductAsync(services, caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<ProductFeedPart>(part => ProductFeedPartDisplayDriver.Apply(model, part)));

        if (item is null)
        {
            return saveError;
        }

        var saved = GetPart<ProductFeedPart>(item);

        return Json(new
        {
            contentItemId = item.ContentItemId,
            product = item.DisplayText,
            brand = saved.Brand,
            gtin = saved.Gtin,
            mpn = saved.Mpn,
            condition = saved.Condition,
            googleProductCategory = saved.GoogleProductCategory,
            excludeFromFeeds = saved.ExcludeFromFeeds,
            showToAgents = saved.ShowToAgents,
            agentCheckout = saved.AgentCheckout,
            published,
            message = published ? "The feed details were saved and published." : "The feed details were saved in a draft.",
        });
    }

    // yes, no or default (the site's setting); left out keeps the stored choice.
    private static string ReadChoice(AIFunctionArguments arguments, string name, bool? current)
        => Has(arguments, name)
            ? ReadString(arguments, name) switch
            {
                "yes" => "yes",
                "no" => "no",
                _ => string.Empty,
            }
            : ProductFeedPartDisplayDriver.ToChoiceValue(current);
}
