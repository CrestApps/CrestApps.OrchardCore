using System.Security.Claims;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// A self-service order tool for the signed-in buyer, as their storefront account (account/orders) works: it needs
/// <see cref="OrderPermissions.ViewOwnOrders"/>, acts only for the caller, never takes another person's id, and finds
/// only the caller's own orders through <see cref="AccountOrderService"/>; an order of someone else reads as not found.
/// </summary>
internal abstract class MyOrdersAIToolBase : OrdersAIToolBase
{
    /// <inheritdoc/>
    protected override Permission Permission => OrderPermissions.ViewOwnOrders;

    /// <summary>
    /// Finds an order by its id or number, then lets <paramref name="isAllowed"/> say whether the caller may use it.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="arguments">The arguments, with <c>orderId</c> or <c>orderNumber</c>.</param>
    /// <param name="isAllowed">Whether the caller may use the order found.</param>
    /// <param name="refused">How a refusal starts, such as "Nothing was found".</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The order, or the sentence that says it was not found.</returns>
    protected static async Task<(Order Order, string Error)> FindMyOrderAsync(
        IServiceProvider services,
        AIFunctionArguments arguments,
        Func<Order, Task<bool>> isAllowed,
        string refused,
        CancellationToken cancellationToken)
    {
        var store = services.GetRequiredService<IOrderStore>();
        Order order;
        string asked;

        if (ReadString(arguments, "orderId") is { } orderId)
        {
            order = await store.FindByIdAsync(orderId, cancellationToken);
            asked = $"the id '{orderId}'";
        }
        else if (ReadString(arguments, "orderNumber")?.TrimStart('#') is { Length: > 0 } number)
        {
            order = await store.FindByNumberAsync(number.ToUpperInvariant(), cancellationToken)
                ?? await store.FindByNumberAsync(number, cancellationToken);
            asked = $"the number '{number}'";
        }
        else
        {
            return (null, $"{refused}: give the order's id or its number. Use listMyOrders to find it.");
        }

        // Someone else's order reads exactly as an order that doesn't exist.
        return order is not null && await isAllowed(order)
            ? (order, null)
            : (null, $"{refused}: you have no order with {asked}. Use listMyOrders to find it.");
    }

    /// <summary>
    /// Gets the account pages' rules for the caller's orders.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The account order service.</returns>
    protected static AccountOrderService AccountOrders(IServiceProvider services)
        => services.GetRequiredService<AccountOrderService>();

    /// <summary>
    /// Gets the caller's user id.
    /// </summary>
    /// <param name="caller">The caller.</param>
    /// <returns>The user id.</returns>
    protected static string GetUserId(ClaimsPrincipal caller)
        => AccountOrderService.GetUserId(caller);
}
