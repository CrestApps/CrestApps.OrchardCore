using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Sends one order's abandoned-checkout recovery email now, through <see cref="CheckoutRecoveryService.SendAsync"/>, the
/// same send the checkout recovery background task makes: what the buyer chose and a signed link back. It doesn't wait
/// for the delay of Settings › Commerce › Orders, but sends only once per order, only for an order the buyer left unpaid,
/// and not when they paid for an order since. It always asks for approval, because it emails a buyer.
/// </summary>
internal sealed class SendCheckoutRecoveryEmailTool : OrdersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "sendCheckoutRecoveryEmail";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "orderId": {
          "type": "string",
          "description": "The order's id, from listOrders."
        },
        "orderNumber": {
          "type": "string",
          "description": "The order's number, when the id is not known."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Emails the buyer of an unpaid or left checkout its recovery email now: what they chose and a link back to finish paying. It is sent once per order, only for an order awaiting payment or canceled because the buyer left, failed to pay or let the checkout expire, and not when the buyer paid for an order since.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (order, error) = await FindOrderAsync(services, arguments, cancellationToken);

        if (order is null)
        {
            return error.Replace("Nothing was done", "Nothing was sent", StringComparison.Ordinal);
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlierError)
        {
            return earlierError;
        }

        var outcome = await services.GetRequiredService<CheckoutRecoveryService>().SendAsync(order, cancellationToken);

        if (outcome != CheckoutRecoveryOutcome.Sent)
        {
            return outcome switch
            {
                CheckoutRecoveryOutcome.EmailNotSetUp => "Nothing was sent: the site's email is not set up.",
                CheckoutRecoveryOutcome.NotLeft => $"Nothing was sent: order {order.OrderNumber} is {ToCamel(order.Status.ToString())}, not a checkout the buyer left unpaid.",
                CheckoutRecoveryOutcome.AlreadySent => $"Nothing was sent: order {order.OrderNumber} already had its recovery email on {await LocalTimeAsync(services, order.RecoveryEmailSentUtc)}; a buyer gets one.",
                CheckoutRecoveryOutcome.NoItems => $"Nothing was sent: order {order.OrderNumber} has no items to come back to.",
                CheckoutRecoveryOutcome.NoEmail => $"Nothing was sent: order {order.OrderNumber} has no email to reach the buyer; they left before giving one.",
                CheckoutRecoveryOutcome.PaidSince => $"Nothing was sent: the buyer of order {order.OrderNumber} has paid for an order since.",
                CheckoutRecoveryOutcome.NoBaseUrl => "Nothing was sent: the site's base URL is not set, so the email can't link back to the checkout. Set it in Settings › General.",
                _ => $"Nothing was sent: the email service did not send the recovery email of order {order.OrderNumber}. Try again later.",
            };
        }

        if (await CommitAsync(services, cancellationToken) is { } commitError)
        {
            return commitError;
        }

        return Json(new
        {
            orderId = order.ItemId,
            number = order.OrderNumber,
            sent = await LocalTimeAsync(services, order.RecoveryEmailSentUtc),
            message = $"The recovery email of order {order.OrderNumber} was sent. The buyer gets no other: the background task skips an order once it was sent.",
        });
    }
}
