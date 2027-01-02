using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Makes a return for a buyer who brings or sends something back and didn't ask for it online, such as somebody at the
/// counter without a receipt. The return waits like a buyer's own request: nothing is received, refunded or emailed.
/// </summary>
internal sealed class CreateOrderReturnTool : OrdersAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "createOrderReturn";

    private const int MaxLines = 100;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "orderId": {
          "type": "string",
          "description": "The id of the order the items were bought with, from listOrders."
        },
        "orderNumber": {
          "type": "string",
          "description": "The order's number, when the id is not known."
        },
        "lines": {
          "type": "array",
          "description": "What comes back.",
          "items": {
            "type": "object",
            "properties": {
              "lineId": {
                "type": "string",
                "description": "The order's line, from getOrder."
              },
              "sku": {
                "type": "string",
                "description": "The item's SKU instead of lineId, when only one line of the order has it."
              },
              "quantity": {
                "type": "integer",
                "description": "How many units come back."
              },
              "reason": {
                "type": "string",
                "description": "Why, as one of the store's return reasons. A reason that is not one of them is answered with the list."
              }
            },
            "required": ["quantity", "reason"],
            "additionalProperties": false
          }
        },
        "resolution": {
          "type": "string",
          "enum": ["refund", "exchange"],
          "description": "What the buyer wants: their money back (the default) or something else instead."
        },
        "exchangeFor": {
          "type": "string",
          "description": "For an exchange: what they want instead, such as another size."
        },
        "comment": {
          "type": "string",
          "description": "What else the buyer said, kept with the return."
        },
        "afterWindow": {
          "type": "boolean",
          "description": "true to make the return although the store's return window is over. Only when the user said so themselves, never by your own choice."
        }
      },
      "required": ["lines"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Makes a return for a buyer of a paid order, such as somebody at the counter without a receipt. Find the order first with listOrders, by the customer's name or what they bought. Nothing is received, refunded or emailed yet: receiveOrderReturn records the items, and a refund is previewed and made after that.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var resolution = ReadString(arguments, "resolution")?.ToLowerInvariant() ?? "refund";

        if (resolution is not ("refund" or "exchange"))
        {
            return "Nothing was done: resolution must be refund or exchange.";
        }

        var exchangeFor = ReadString(arguments, "exchangeFor");

        if (resolution == "exchange" && exchangeFor is null)
        {
            return "Nothing was done: say what the buyer wants instead, in exchangeFor.";
        }

        var (order, error) = await FindOrderAsync(services, arguments, cancellationToken);

        if (order is null)
        {
            return error;
        }

        if (order.Status != OrderStatus.Paid)
        {
            return $"Nothing was done: order {order.OrderNumber} is {ToCamel(order.Status.ToString())}, and only the items of a paid order can be returned.";
        }

        var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<ReturnSettings>();

        if (resolution == "exchange" && !settings.AllowExchanges)
        {
            return "Nothing was done: this store does not exchange items. Make the return for a refund.";
        }

        if (ReadBool(arguments, "afterWindow") != true && !OrderReturnPolicy.IsOpen(order, settings, services.GetRequiredService<IClock>().UtcNow))
        {
            return $"Nothing was done: the store takes items back for {settings.WindowDays} days, and order {order.OrderNumber} was paid on {(await LocalTimeAsync(services, order.PaidUtc))?.Substring(0, 10)}. Tell the user. If they want to make an exception, call this again with afterWindow set to true.";
        }

        var service = services.GetRequiredService<OrderReturnService>();
        var returnable = await service.GetReturnableByStaffAsync(order, cancellationToken);
        var (lines, linesError) = ReadLines(arguments, order, returnable, settings.GetReasons());

        if (linesError is not null)
        {
            return linesError;
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlierError)
        {
            return earlierError;
        }

        var (created, problems) = await service.RequestAsync(order, new OrderReturnRequest
        {
            Lines = lines,
            Resolution = resolution == "exchange" ? OrderReturnResolution.Exchange : OrderReturnResolution.Refund,
            ExchangeFor = exchangeFor,
            Comment = ReadString(arguments, "comment"),
            StaffName = GetActor(caller) ?? "AI",
        }, cancellationToken);

        if (problems.Count > 0)
        {
            return $"Nothing was done: {string.Join(" ", problems)}";
        }

        if (await CommitAsync(services, cancellationToken) is { } commitError)
        {
            return commitError;
        }

        return Json(new
        {
            id = created.ItemId,
            number = created.Number,
            orderNumber = created.OrderNumber,
            customer = created.CustomerName,
            status = ReturnToolSupport.NameOf(created.Status),
            resolution,
            lines = created.Lines.Select(line => new { lineId = line.LineId, title = line.Title, sku = line.Sku, quantity = line.Quantity, unitPaid = line.UnitPrice, paidAmount = line.PaidAmount, reason = line.Reason }),
            itemsValue = OrderReturnPolicy.GetItemsValue(created),
            currency = created.Currency,
            message = $"Return {created.Number} made. The buyer was not emailed, and nothing was received or refunded. When the items are here, record them with receiveOrderReturn; to have the buyer emailed how to send them, approve it with updateOrderReturnStatus.",
        });
    }

    private static (List<(string LineId, int Quantity, string Reason)> Lines, string Error) ReadLines(AIFunctionArguments arguments, Order order, IReadOnlyDictionary<string, int> returnable, IReadOnlyList<string> reasons)
    {
        if (ReadJson(arguments, "lines") is not { ValueKind: JsonValueKind.Array } entries || entries.GetArrayLength() is 0 or > MaxLines)
        {
            return (null, $"Nothing was done: say what comes back in lines, from 1 to {MaxLines}.");
        }

        var lines = new List<(string LineId, int Quantity, string Reason)>();

        foreach (var entry in entries.EnumerateArray())
        {
            var (line, error) = FindLine(entry, order);

            if (error is not null)
            {
                return (null, error);
            }

            var title = OrderLineText.Describe(line);

            if (lines.Any(other => other.LineId == line.LineId))
            {
                return (null, $"Nothing was done: {title} is given twice. Give each line once, with all its units.");
            }

            if (ReadText(entry, "quantity") is not { } text || !int.TryParse(text, out var quantity) || quantity < 1)
            {
                return (null, $"Nothing was done: say how many of {title} come back, 1 or more.");
            }

            var left = returnable.GetValueOrDefault(line.LineId);

            if (quantity > left)
            {
                return (null, left == 0
                    ? $"Nothing was done: {title} can't be returned. It is not something to send back, or another return already covers it; see listOrderReturns."
                    : $"Nothing was done: only {left} of {title} can still be returned.");
            }

            if (ReadText(entry, "reason") is not { } reason || reasons.FirstOrDefault(known => string.Equals(known, reason, StringComparison.OrdinalIgnoreCase)) is not { } listed)
            {
                return (null, $"Nothing was done: the reason for {title} must be one of: {string.Join(", ", reasons)}. Put the buyer's own words in comment.");
            }

            lines.Add((line.LineId, quantity, listed));
        }

        return (lines, null);
    }

    private static (OrderLine Line, string Error) FindLine(JsonElement entry, Order order)
    {
        if (entry.ValueKind != JsonValueKind.Object)
        {
            return (null, "Nothing was done: each line must be an object with lineId or sku, quantity and reason.");
        }

        if (ReadText(entry, "lineId") is { } lineId)
        {
            return order.Lines.FirstOrDefault(line => line.LineId == lineId) is { } byId
                ? (byId, null)
                : (null, $"Nothing was done: order {order.OrderNumber} has no line '{lineId}'. Use getOrder for its lines.");
        }

        if (ReadText(entry, "sku") is not { } sku)
        {
            return (null, "Nothing was done: say which item comes back, by lineId from getOrder or by sku.");
        }

        var matches = order.Lines.Where(line => string.Equals(line.Sku, sku, StringComparison.OrdinalIgnoreCase)).ToArray();

        return matches.Length == 1
            ? (matches[0], null)
            : (null, matches.Length == 0
                ? $"Nothing was done: nothing on order {order.OrderNumber} has the SKU '{sku}'. Use getOrder for its lines."
                : $"Nothing was done: several lines of order {order.OrderNumber} have the SKU '{sku}'. Give the lineId from getOrder.");
    }

    private static string ReadText(JsonElement entry, string name)
    {
        if (!entry.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
