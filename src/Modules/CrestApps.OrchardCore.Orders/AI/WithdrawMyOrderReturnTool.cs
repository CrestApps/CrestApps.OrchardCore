using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Withdraws one of the signed-in buyer's own return requests that the store hasn't answered yet, as the Withdraw button
/// of their order page does (<see cref="AccountOrderService.FindOwnPaidAsync"/>, then
/// <see cref="OrderReturnService.WithdrawFromOrderAsync"/>). A return of someone else's order reads as not found.
/// </summary>
internal sealed class WithdrawMyOrderReturnTool : MyOrdersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "withdrawMyOrderReturn";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "returnId": {
          "type": "string",
          "description": "The return's id, from getMyOrder."
        }
      },
      "required": ["returnId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Takes back one of your own return requests while the store hasn't answered it yet. getMyOrder lists an order's returns and which can still be withdrawn.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "returnId") is not { } returnId)
        {
            return "Nothing was withdrawn: give the return's id. Use getMyOrder to find it.";
        }

        var notFound = $"Nothing was withdrawn: you have no return with the id '{returnId}'. Use getMyOrder to find it.";

        if (await services.GetRequiredService<IOrderReturnStore>().FindByIdAsync(returnId, cancellationToken) is not { } found ||
            await AccountOrders(services).FindOwnPaidAsync(caller, found.OrderId, cancellationToken) is not { } order)
        {
            return notFound;
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlierError)
        {
            return earlierError;
        }

        var (orderReturn, withdrawn) = await services.GetRequiredService<OrderReturnService>().WithdrawFromOrderAsync(order, returnId, cancellationToken);

        if (orderReturn is null)
        {
            return notFound;
        }

        if (!withdrawn)
        {
            return $"Nothing was withdrawn: return {orderReturn.Number} is {ToCamel(orderReturn.Status.ToString())}; only a request the store hasn't answered can be withdrawn.";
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
            message = $"Return {orderReturn.Number} was withdrawn.",
        });
    }
}
