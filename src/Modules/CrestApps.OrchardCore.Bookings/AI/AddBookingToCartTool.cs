using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Carts.Core;
using CrestApps.OrchardCore.Carts.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Bookings.AI;

/// <summary>
/// Adds a bookable product, for the date (or a stay's dates) and option the shopper picked, to the cart of the shopper who
/// calls it, with the same checks as the product page's Add to cart button (the booking cart line handler refuses a date
/// that has passed, is too far ahead, is closed or is full). It takes no cart id, so it can only change the caller's own
/// cart, and it never checks out or pays.
/// </summary>
internal sealed class AddBookingToCartTool : BookingsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "addBookingToCart";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "productId": {
          "type": "string",
          "description": "The bookable product's id, as findBookingAvailability returns it."
        },
        "date": {
          "type": "string",
          "description": "The date as findBookingAvailability returns it: yyyy-MM-dd for a departure or a stay's first night, yyyy-MM-ddTHH:mm for a time slot, in the store's time zone."
        },
        "end": {
          "type": "string",
          "description": "For a stay: the check-out date, as yyyy-MM-dd."
        },
        "optionId": {
          "type": "string",
          "description": "For a product with options such as rooms: the option's id. Not needed when it has one option."
        },
        "quantity": {
          "type": "integer",
          "description": "How many: places on a departure or a time slot, or rooms for a stay. Default: 1."
        }
      },
      "required": ["productId", "date"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    protected override bool ForShoppers => true;

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds a bookable product for the date (or a stay's dates) and option the shopper picked to their own cart, with the same checks as the product page, and returns what the cart holds and the cart's link. The shopper checks out from the cart page; never ask for card details.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var productId = ReadString(arguments, "productId");
        var date = ReadString(arguments, "date");

        if (productId is null || date is null)
        {
            return "Nothing was added: give the productId and the date findBookingAvailability returned.";
        }

        if (!TryReadInt(arguments, "quantity", out var quantity) || quantity is < 1)
        {
            return "Nothing was added: quantity must be a whole number of 1 or more.";
        }

        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;

        if (httpContext is null)
        {
            return "Nothing was added: there is no shopper here to add it for.";
        }

        var item = await services.GetRequiredService<IContentManager>().GetAsync(productId, VersionOptions.Published);

        if (item is null || !item.TryGet<BookingPart>(out _))
        {
            return $"Nothing was added: the store has no bookable product with the id '{productId}'. Use findBookingAvailability to find it.";
        }

        var carts = services.GetRequiredService<ICartService>();

        // A guest's first item starts their cart and gives them its cookie. A request whose response has started, such
        // as a chat connection, can't send one, and the cart would belong to nobody.
        if (httpContext.User?.Identity?.IsAuthenticated != true &&
            httpContext.Response.HasStarted &&
            await carts.GetCurrentAsync(cancellationToken) is null)
        {
            return "Nothing was added: the shopper has no cart yet. Ask them to book from the product's page.";
        }

        var details = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BookingsConstants.Details.Date] = date,
        };

        if (ReadString(arguments, "end") is { } end)
        {
            details[BookingsConstants.Details.End] = end;
        }

        if (ReadString(arguments, "optionId") is { } optionId)
        {
            details[BookingsConstants.Details.Occupancy] = optionId;
        }

        // The cart service finds the caller's cart from the request: the signed-in user's, or the guest's from their
        // cart cookie. The booking cart line handler checks the date and the option.
        var result = await carts.AddAsync(item.ContentItemId, priceId: null, variantId: null, quantity ?? 1, addOns: null, details, cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was added: " + (result.Message?.Value ?? "the booking couldn't be added to the cart.");
        }

        var linkGenerator = services.GetService<LinkGenerator>();

        return Json(new
        {
            added = true,
            product = item.DisplayText,
            date,
            quantity = quantity ?? 1,
            itemsInCart = result.Cart?.ItemCount ?? 0,
            cartLink = linkGenerator?.GetPathByRouteValues(httpContext, CartConstants.RouteNames.Cart, values: null),
            message = result.Message?.Value,
            note = "The shopper checks out from the cart page.",
        });
    }
}
