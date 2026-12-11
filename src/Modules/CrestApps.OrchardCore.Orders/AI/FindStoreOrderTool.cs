using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// "Where is my order" for a shopper who may not be signed in, as the Track my order page finds it
/// (<see cref="GuestOrderLookupService.FindAsync"/>): a paid order found by its number together with the email it was
/// placed with, the guesses limited per client address. Narrower than that page: it answers the order's status and
/// shipping status only, and never returns the order's <c>orders/view/{token}</c> page link, which shows the addresses
/// and is only ever sent to the order's email (<c>emailStoreOrderLinks</c>). A wrong number, a wrong email and too many
/// guesses all get the same answer.
/// </summary>
internal sealed class FindStoreOrderTool : OrdersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "findStoreOrder";

    /// <summary>
    /// The answer when no paid order has the number and email, or the guesses ran out.
    /// </summary>
    public const string NotFoundMessage = "No paid order has that number and email. Check both, or use emailStoreOrderLinks to get the links to every order placed with the email.";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "orderNumber": {
          "type": "string",
          "description": "The order number from the confirmation email."
        },
        "email": {
          "type": "string",
          "description": "The email the order was placed with."
        }
      },
      "required": ["orderNumber", "email"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "For a shopper, signed in or not: finds a paid order by its number and the email it was placed with, and says whether it is paid and whether it has shipped. It returns no address or page link; emailStoreOrderLinks emails the order's page, with its details and tracking, to that email.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override bool RequiresSignIn => false;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var number = ReadString(arguments, "orderNumber");
        var email = ReadString(arguments, "email");

        if (number is null || email is null)
        {
            return "Nothing was found: give the order number and the email the order was placed with.";
        }

        var clientAddress = services.GetService<IHttpContextAccessor>()?.HttpContext?.Connection.RemoteIpAddress?.ToString();
        var order = await services.GetRequiredService<GuestOrderLookupService>().FindAsync(number, email, clientAddress, cancellationToken);

        if (order is null)
        {
            return NotFoundMessage;
        }

        var shipping = order.FulfillmentStatus switch
        {
            OrderFulfillmentStatus.Fulfilled => "shipped",
            OrderFulfillmentStatus.PartiallyFulfilled => "partlyShipped",
            OrderFulfillmentStatus.Unfulfilled => "notShippedYet",
            _ => order.Shipping is null ? "nothingToShip" : "notShippedYet",
        };

        return Json(new
        {
            number = order.OrderNumber,
            status = ToCamel(order.Status.ToString()),
            placed = await LocalTimeAsync(services, order.CreatedUtc),
            shipping,
            note = "Tracking numbers and the order's details are on its page; emailStoreOrderLinks sends the link to the email the order was placed with.",
        });
    }
}
