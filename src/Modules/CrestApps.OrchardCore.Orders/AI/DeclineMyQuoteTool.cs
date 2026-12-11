using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Turns down one of the signed-in buyer's own quotes, as the Decline quote button of their order page does
/// (<see cref="AccountOrderService.IsOwnedBy"/>, then <see cref="QuoteService.DeclineAsync"/>): a quote they asked for or
/// were sent, and are not paying. The quote's order is canceled, which can't be undone, so it asks for approval.
/// </summary>
internal sealed class DeclineMyQuoteTool : MyOrdersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "declineMyQuote";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "orderId": {
          "type": "string",
          "description": "The quote's order id, from listMyOrders."
        },
        "orderNumber": {
          "type": "string",
          "description": "The quote's number, when the id is not known."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Turns down one of your own quotes that you asked for or the store sent, and that you are not paying. The quote is canceled and can't be accepted afterwards.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var userId = GetUserId(caller);
        var (order, error) = await FindMyOrderAsync(services, arguments, found => Task.FromResult(AccountOrderService.IsOwnedBy(found, userId)), "Nothing was declined", cancellationToken);

        if (order is null)
        {
            return error;
        }

        if (!QuoteService.CanDecline(order))
        {
            return order.Quote is null
                ? $"Nothing was declined: {order.OrderNumber} is not a quote."
                : $"Nothing was declined: quote {order.OrderNumber} is {ToCamel(order.Quote.Status.ToString())} and can no longer be turned down.";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlierError)
        {
            return earlierError;
        }

        if (!await services.GetRequiredService<QuoteService>().DeclineAsync(order, GetActor(caller), cancellationToken))
        {
            return $"Nothing was declined: quote {order.OrderNumber} could not be turned down.";
        }

        if (await CommitAsync(services, cancellationToken) is { } commitError)
        {
            return commitError;
        }

        return Json(new
        {
            orderId = order.ItemId,
            number = order.OrderNumber,
            status = ToCamel(order.Status.ToString()),
            message = $"You turned down quote {order.OrderNumber}.",
        });
    }
}
