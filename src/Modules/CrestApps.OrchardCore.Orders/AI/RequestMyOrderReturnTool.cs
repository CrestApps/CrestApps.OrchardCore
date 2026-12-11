using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Asks to return items of one of the signed-in buyer's own paid orders, as the Return items form of their account does
/// (<see cref="AccountOrderService.FindOwnPaidAsync"/>, then <see cref="OrderReturnService.RequestAsync"/>): the lines and
/// quantities, a reason from the store's list for each, a refund or an exchange (when the store allows exchanges) and a
/// comment. The store answers the request; nothing is refunded by asking.
/// </summary>
internal sealed class RequestMyOrderReturnTool : MyOrdersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "requestMyOrderReturn";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "orderId": {
          "type": "string",
          "description": "The order's id, from listMyOrders."
        },
        "orderNumber": {
          "type": "string",
          "description": "The order's number, when the id is not known."
        },
        "lines": {
          "type": "array",
          "description": "What to send back: each line's id from getMyOrder, how many, and why (one of the reasons getMyOrder lists).",
          "items": {
            "type": "object",
            "properties": {
              "lineId": { "type": "string" },
              "quantity": { "type": "integer" },
              "reason": { "type": "string" }
            },
            "required": ["lineId", "quantity", "reason"]
          }
        },
        "resolution": {
          "type": "string",
          "enum": ["refund", "exchange"],
          "description": "refund (the default) or exchange, when the store allows exchanges."
        },
        "exchangeFor": {
          "type": "string",
          "description": "For an exchange: what you would like instead, such as another size or color."
        },
        "comment": {
          "type": "string",
          "description": "Anything else the store should know."
        }
      },
      "required": ["lines"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Asks the store to take back items of one of your own paid orders: the lines and quantities, a reason for each from the store's list, a refund or an exchange, and a comment. The store answers by email; asking refunds nothing. getMyOrder shows what can be returned and the reasons.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var accountOrders = AccountOrders(services);
        var (order, error) = await FindMyOrderAsync(services, arguments, found => accountOrders.CanReturnAsync(caller, found), "Nothing was requested", cancellationToken);

        if (order is null)
        {
            return error + " Only a paid order can be returned.";
        }

        var resolution = ReadString(arguments, "resolution")?.ToLowerInvariant();

        if (resolution is not (null or "refund" or "exchange"))
        {
            return "Nothing was requested: resolution must be refund or exchange.";
        }

        if (ReadJson(arguments, "lines") is not { ValueKind: JsonValueKind.Array } linesJson)
        {
            return "Nothing was requested: give the lines to return, each with its lineId, quantity and reason. Use getMyOrder to see them.";
        }

        var lines = new List<(string LineId, int Quantity, string Reason)>();

        foreach (var entry in linesJson.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object ||
                !entry.TryGetProperty("lineId", out var lineId) || lineId.ValueKind != JsonValueKind.String ||
                !entry.TryGetProperty("quantity", out var quantity) || !quantity.TryGetInt32(out var count))
            {
                return "Nothing was requested: each line needs its lineId, a whole-number quantity and a reason.";
            }

            lines.Add((lineId.GetString(), count, entry.TryGetProperty("reason", out var reason) && reason.ValueKind == JsonValueKind.String ? reason.GetString() : null));
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlierError)
        {
            return earlierError;
        }

        var (orderReturn, problems) = await services.GetRequiredService<OrderReturnService>().RequestAsync(order, new OrderReturnRequest
        {
            Lines = lines,
            Resolution = resolution == "exchange" ? OrderReturnResolution.Exchange : OrderReturnResolution.Refund,
            ExchangeFor = ReadString(arguments, "exchangeFor"),
            Comment = ReadString(arguments, "comment"),
        }, cancellationToken);

        if (orderReturn is null)
        {
            return "Nothing was requested: " + string.Join(" ", problems);
        }

        if (await CommitAsync(services, cancellationToken) is { } commitError)
        {
            return commitError;
        }

        return Json(new
        {
            returnId = orderReturn.ItemId,
            number = orderReturn.Number,
            orderNumber = order.OrderNumber,
            status = ToCamel(orderReturn.Status.ToString()),
            resolution = ToCamel(orderReturn.Resolution.ToString()),
            lines = orderReturn.Lines.Select(line => new
            {
                lineId = line.LineId,
                title = line.Title,
                quantity = line.Quantity,
                reason = line.Reason,
            }).ToArray(),
            message = $"Return {orderReturn.Number} was asked for. The store answers by email; until it does, withdrawMyOrderReturn takes the request back.",
        });
    }
}
