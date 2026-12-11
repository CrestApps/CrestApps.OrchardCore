using System.Security.Claims;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// What a signed-in buyer sees of their own orders in their storefront account, for the account pages and the
/// self-service AI tools alike: their placed orders, the orders the store sent them to pay or quote, and which of them
/// they may open or return. An order of someone else reads as not found.
/// </summary>
public sealed class AccountOrderService
{
    /// <summary>
    /// The most open quotes and orders sent to pay a list shows.
    /// </summary>
    public const int MaxOpen = 50;

    private readonly IOrderStore _orderStore;
    private readonly IOrderOperationsService _operations;
    private readonly IAuthorizationService _authorizationService;

    public AccountOrderService(
        IOrderStore orderStore,
        IOrderOperationsService operations,
        IAuthorizationService authorizationService)
    {
        _orderStore = orderStore;
        _operations = operations;
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Gets the id of the signed-in user.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The user's id, or <see langword="null"/>.</returns>
    public static string GetUserId(ClaimsPrincipal user)
        => user?.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null;

    /// <summary>
    /// Returns whether the order is the user's own.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="userId">The user's id.</param>
    public static bool IsOwnedBy(Order order, string userId)
        => order is not null && !string.IsNullOrEmpty(userId) && string.Equals(order.UserId, userId, StringComparison.Ordinal);

    /// <summary>
    /// Returns whether a draft is one the buyer sees: a quote they asked for or were sent, an order waiting for an
    /// approval, or an order the store sent them to pay.
    /// </summary>
    /// <param name="draft">The draft order.</param>
    public static bool IsOpenDraft(Order draft)
        => draft is not null && (draft.Quote is not null || draft.Approval is not null || draft.Invoice?.SentUtc is not null);

    /// <summary>
    /// Returns whether the buyer's account shows the order: a placed order, or a draft that is open to them.
    /// </summary>
    /// <param name="order">The order.</param>
    public static bool IsShownToBuyer(Order order)
        => order is not null && (order.Status != OrderStatus.Draft || IsOpenDraft(order));

    /// <summary>
    /// Returns whether the user may open the order in their account: it is their own, shown to buyers, and they may view
    /// their own orders.
    /// </summary>
    /// <param name="user">The signed-in user.</param>
    /// <param name="order">The order.</param>
    public async Task<bool> CanViewAsync(ClaimsPrincipal user, Order order)
        => IsShownToBuyer(order) &&
            IsOwnedBy(order, GetUserId(user)) &&
            await _authorizationService.AuthorizeAsync(user, OrderPermissions.ViewOwnOrders);

    /// <summary>
    /// Returns whether the user may ask to return items of the order, or withdraw such a request: it is their own paid
    /// order, and they may view their own orders.
    /// </summary>
    /// <param name="user">The signed-in user.</param>
    /// <param name="order">The order.</param>
    public async Task<bool> CanReturnAsync(ClaimsPrincipal user, Order order)
        => order?.Status == OrderStatus.Paid &&
            IsOwnedBy(order, GetUserId(user)) &&
            await _authorizationService.AuthorizeAsync(user, OrderPermissions.ViewOwnOrders);

    /// <summary>
    /// Returns whether the user may open the order's invoice from their account: it is their own and not canceled.
    /// </summary>
    /// <param name="user">The signed-in user.</param>
    /// <param name="order">The order.</param>
    public async Task<bool> CanOpenInvoiceAsync(ClaimsPrincipal user, Order order)
        => order is not null &&
            order.Status is not OrderStatus.Canceled &&
            IsOwnedBy(order, GetUserId(user)) &&
            await _authorizationService.AuthorizeAsync(user, OrderPermissions.ViewOwnOrders);

    /// <summary>
    /// Finds one of the user's orders their account shows, or <see langword="null"/>.
    /// </summary>
    /// <param name="user">The signed-in user.</param>
    /// <param name="orderId">The order's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<Order> FindOwnAsync(ClaimsPrincipal user, string orderId, CancellationToken cancellationToken = default)
    {
        var order = string.IsNullOrEmpty(orderId) ? null : await _orderStore.FindByIdAsync(orderId, cancellationToken);

        return await CanViewAsync(user, order) ? order : null;
    }

    /// <summary>
    /// Finds one of the user's paid orders, to return items of, or <see langword="null"/>.
    /// </summary>
    /// <param name="user">The signed-in user.</param>
    /// <param name="orderId">The order's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<Order> FindOwnPaidAsync(ClaimsPrincipal user, string orderId, CancellationToken cancellationToken = default)
    {
        var order = string.IsNullOrEmpty(orderId) ? null : await _orderStore.FindByIdAsync(orderId, cancellationToken);

        return await CanReturnAsync(user, order) ? order : null;
    }

    /// <summary>
    /// Lists a page of the user's placed orders (awaiting payment, paid and canceled), newest first, with the quotes and
    /// orders sent to pay that are open to them, and which placed orders still owe money (an order paid offline owes
    /// until the money arrives).
    /// </summary>
    /// <param name="userId">The user's id.</param>
    /// <param name="skip">How many placed orders to skip.</param>
    /// <param name="take">How many placed orders to return.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<AccountOrderList> ListAsync(string userId, int skip, int take, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return new AccountOrderList(0, [], [], new HashSet<string>(StringComparer.Ordinal));
        }

        var (count, orders) = await _orderStore.PageAsync(new OrderQuery
        {
            UserId = userId,
            Statuses = [OrderStatus.AwaitingPayment, OrderStatus.Paid, OrderStatus.Canceled],
        }, skip, take, cancellationToken);

        // Quotes asked for and orders sent to pay sit apart: they aren't orders placed yet.
        var (_, drafts) = await _orderStore.PageAsync(new OrderQuery
        {
            UserId = userId,
            Statuses = [OrderStatus.Draft],
        }, 0, MaxOpen, cancellationToken);

        var owed = new HashSet<string>(StringComparer.Ordinal);

        foreach (var order in orders)
        {
            if (await _operations.IsOwedAsync(order, cancellationToken))
            {
                owed.Add(order.ItemId);
            }
        }

        return new AccountOrderList(count, orders, [.. drafts.Where(IsOpenDraft)], owed);
    }
}

/// <summary>
/// A page of a buyer's orders in their account.
/// </summary>
/// <param name="Count">How many placed orders the buyer has in all.</param>
/// <param name="Orders">The page of placed orders, newest first.</param>
/// <param name="Open">The quotes and orders sent to pay that are open to the buyer.</param>
/// <param name="OwedOrderIds">The ids of the placed orders on the page that still owe money.</param>
public sealed record AccountOrderList(int Count, IReadOnlyList<Order> Orders, IReadOnlyList<Order> Open, ISet<string> OwedOrderIds);
