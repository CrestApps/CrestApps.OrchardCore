using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Products.Core.Feeds;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using YesSql;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Inventory.AI;

/// <summary>
/// Asks, for a shopper, for an email when a sold-out product or variant is back in stock, as the product page's "Email me
/// when it's back" form does (<see cref="StockAlertService.SubscribeAsync"/>): only for a counted item that can't be
/// bought now, once per email address, at most <see cref="StockAlertService.MaxPerEmailPerDay"/> requests an address a
/// day and <see cref="StockAlertRequestLimiter.MaxPerAddressPerHour"/> an hour from one visitor. The shopper doesn't need
/// to be signed in; a signed-in shopper's request is kept under their account, as the form does. It takes the item id the
/// store's search gives (a SKU, a product's content item id, or a product's and a variant's id joined by a dash).
/// </summary>
internal sealed class SubscribeToStockAlertTool : InventoryAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "subscribeToStockAlert";

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The item id of the sold-out product or variant, as searchStoreProducts or getStoreProduct return it." },
            "variantId": { "type": "string", "description": "The variant's id, only when id is a product's content item id and the shopper wants one of its variants." },
            "email": { "type": "string", "description": "The shopper's email address, which the back-in-stock email goes to. Ask the shopper for it; never guess it." }
          },
          "required": ["id", "email"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Asks for a back-in-stock email for a sold-out product or variant, sent once to the shopper's email address when it can be bought again. The shopper does not need to be signed in.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override bool ForShoppers => true;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var id = ReadString(arguments, "id");
        var email = ReadString(arguments, "email");

        if (id is null || email is null)
        {
            return "Nothing was saved: give the item id of the product or variant and the shopper's email address.";
        }

        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;

        if (httpContext is null)
        {
            return "Nothing was saved: a back-in-stock email can only be asked for by a visitor of the store's pages.";
        }

        if (!services.GetRequiredService<StockAlertRequestLimiter>().TryCount(httpContext.Connection?.RemoteIpAddress?.ToString()))
        {
            return "Nothing was saved: too many requests from here. Try again in an hour.";
        }

        var contentItemId = id;
        var variantId = ReadString(arguments, "variantId");

        // The store's search gives SKUs and joined ids; the resolver reads them back as the checkout does.
        if (services.GetService<IProductItemIdResolver>() is { } resolver && await resolver.ResolveAsync(id, cancellationToken) is { } reference)
        {
            contentItemId = reference.ContentItemId;
            variantId = reference.VariantId ?? variantId;
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } error)
        {
            return error;
        }

        var userId = caller?.FindFirstValue(ClaimTypes.NameIdentifier);
        var result = await services.GetRequiredService<StockAlertService>().SubscribeAsync(contentItemId, variantId, email, userId, cancellationToken);

        if (result.Succeeded)
        {
            try
            {
                await services.GetRequiredService<YesSqlSession>().SaveChangesAsync(cancellationToken);
            }
            catch (ConcurrencyException)
            {
                MarkSessionClosed(services);

                return "Nothing was saved: the request could not be kept right now. Ask again in your next message.";
            }
        }

        return Json(new
        {
            subscribed = result.Succeeded,
            message = result.Message,
        });
    }
}
