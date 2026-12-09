using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Turns the signed-in buyer's own cart into a quote request, as the Ask for a quote form of the cart does
/// (<see cref="QuoteService.CanRequestAsync"/>, then <see cref="QuoteService.RequestAsync(ClaimsPrincipal, string, string, CancellationToken)"/>):
/// a draft order of the cart's lines with their message and purchase order number, for the store to price and send. The
/// cart is emptied. The cart is the one of the buyer's own browser session, so the tool refuses when the session it runs
/// in is not the caller's.
/// </summary>
internal sealed class RequestQuoteTool : MyOrdersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "requestQuote";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "message": {
          "type": "string",
          "description": "What the store should know, such as quantities, dates or delivery needs; at most 2,000 characters."
        },
        "purchaseOrderNumber": {
          "type": "string",
          "description": "Your purchase order number, at most 64 characters."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Turns your cart into a quote request for the store to price, with a message and a purchase order number; the cart is emptied. The store emails the quote, which you accept by paying it or turn down with declineMyQuote.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var quotes = services.GetRequiredService<QuoteService>();

        if (!await quotes.CanRequestAsync(caller))
        {
            return "Nothing was requested: this store doesn't take quote requests.";
        }

        // The cart service reads the cart of the request's signed-in user, so it has to be the caller's own session.
        var sessionUserId = AccountOrderService.GetUserId(services.GetService<IHttpContextAccessor>()?.HttpContext?.User);

        if (!string.Equals(sessionUserId, GetUserId(caller), StringComparison.Ordinal))
        {
            return "Nothing was requested: your cart can only be read in your own signed-in session on the store. Ask for the quote from the cart page instead.";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlierError)
        {
            return earlierError;
        }

        var (quote, problems) = await quotes.RequestAsync(caller, ReadString(arguments, "message"), ReadString(arguments, "purchaseOrderNumber"), cancellationToken);

        if (quote is null)
        {
            return "Nothing was requested: " + string.Join(" ", problems);
        }

        return Json(new
        {
            orderId = quote.ItemId,
            number = quote.OrderNumber,
            lines = (quote.Lines ?? []).Select(line => new
            {
                title = line.Title,
                variant = line.VariantTitle,
                quantity = line.Quantity,
            }).ToArray(),
            orderPage = GetAdminPath(services, "AccountOrder", new { orderId = quote.ItemId }),
            message = $"The store got your quote request {quote.OrderNumber} and will email the quote. Your cart was emptied.",
        });
    }
}
