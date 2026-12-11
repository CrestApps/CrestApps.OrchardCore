using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Inventory.AI;

/// <summary>
/// Sets how a product's stock is kept, as the product's Inventory card does, with its rules
/// (<see cref="InventoryPartRules"/>): whether stock is counted, whether it may be sold when none is left (a backorder),
/// the low-stock threshold (none for the site's default, never negative), and the release day, before which buyers
/// pre-order it when backorders are allowed. The counts themselves are changed with the stock tools. Fields left out keep
/// their values. It needs <c>EditContent</c> on the product, as the product editor, and publishes the change unless asked to save a draft (<see cref="ProductChangeService"/>).
/// </summary>
internal sealed class SetProductStockTrackingTool : InventoryAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductStockTracking";

    private const string DateFormat = "yyyy-MM-dd";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts or listStockItems." },
            "trackInventory": { "type": "boolean", "description": "true to count the product's stock; false to stop counting it, so it can always be bought. Left out keeps it." },
            "allowBackorder": { "type": "boolean", "description": "true to let buyers order it when none is left (a backorder, or a pre-order before the release day). Left out keeps it." },
            "lowStockThreshold": { "type": ["integer", "null"], "description": "How few available units count as low stock, 0 or more; null to use the site's default. Left out keeps it." },
            "releaseDate": { "type": ["string", "null"], "description": "The day the product is released, as yyyy-MM-dd; null for none. With backorders allowed, buyers pre-order it until then while none are in stock. Left out keeps it." },
            "publish": { "type": "boolean", "description": "{{ProductChangeService.PublishDescription}}" }
          },
          "required": ["contentItemId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Turns stock counting on or off for a product and sets whether backorders are allowed, its low-stock threshold and its release (pre-order) date. Fields left out keep their values.";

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

        if (!ProductChangeService.HasPart(type, nameof(InventoryPart)))
        {
            return $"Nothing was changed: the product type '{latest.ContentType}' has no Inventory part, so its stock is not kept. Add the part to the content type first.";
        }

        var current = latest.TryGet<InventoryPart>(out var currentPart) ? currentPart : new InventoryPart();
        var trackInventory = current.TrackInventory;
        var allowBackorder = current.AllowBackorder;
        var threshold = current.LowStockThreshold;
        var releaseDate = current.ReleaseDateUtc;

        if (arguments.ContainsKey("trackInventory"))
        {
            if (ReadBool(arguments, "trackInventory") is not { } value)
            {
                return "Nothing was changed: trackInventory must be true or false.";
            }

            trackInventory = value;
        }

        if (arguments.ContainsKey("allowBackorder"))
        {
            if (ReadBool(arguments, "allowBackorder") is not { } value)
            {
                return "Nothing was changed: allowBackorder must be true or false.";
            }

            allowBackorder = value;
        }

        if (arguments.ContainsKey("lowStockThreshold"))
        {
            threshold = ReadInt(arguments, "lowStockThreshold");

            if (threshold is null && ReadJson(arguments, "lowStockThreshold") is not null)
            {
                return "Nothing was changed: lowStockThreshold must be a whole number, or null for the site's default.";
            }

            if (!InventoryPartRules.IsThreshold(threshold))
            {
                return "Nothing was changed: the low-stock threshold can't be negative.";
            }
        }

        if (arguments.ContainsKey("releaseDate"))
        {
            var text = ReadString(arguments, "releaseDate");

            if (text is null)
            {
                releaseDate = null;
            }
            else if (DateTime.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                releaseDate = InventoryPartRules.ToStoredReleaseDate(day);
            }
            else
            {
                return "Nothing was changed: give the release date as yyyy-MM-dd, such as 2027-03-01, or null for none.";
            }
        }

        var (item, published, saveError) = await products.SaveAsync(caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<InventoryPart>(part =>
            {
                part.TrackInventory = trackInventory;
                part.AllowBackorder = allowBackorder;
                part.LowStockThreshold = threshold;
                part.ReleaseDateUtc = releaseDate;
            }));

        if (item is null)
        {
            return saveError;
        }

        var saved = item.TryGet<InventoryPart>(out var savedPart) ? savedPart : new InventoryPart();
        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<InventorySettings>();

        return Json(new
        {
            contentItemId = item.ContentItemId,
            product = item.DisplayText,
            trackInventory = saved.TrackInventory,
            allowBackorder = saved.AllowBackorder,
            lowStockThreshold = saved.LowStockThreshold,
            defaultLowStockThreshold = settings.DefaultLowStockThreshold,
            releaseDate = InventoryPartRules.ToReleaseDay(saved.ReleaseDateUtc)?.ToString(DateFormat, CultureInfo.InvariantCulture),
            published,
            message = (published ? "The stock settings were saved and published." : "The stock settings were saved in a draft; the shop uses them once the product is published.")
                + " The product's stock items follow them once the save is done; change the counts with adjustStock or importStockCounts.",
        });
    }
}
