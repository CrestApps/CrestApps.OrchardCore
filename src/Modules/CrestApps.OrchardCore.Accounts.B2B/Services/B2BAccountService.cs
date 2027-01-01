using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Accounts.B2B.Services;

/// <summary>
/// The account a signed-in user buys for, and what they may do for it.
/// </summary>
public sealed class B2BAccountService
{
    private readonly IB2BAccountStore _store;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly Dictionary<string, B2BAccount> _byUser = new(StringComparer.Ordinal);

    public B2BAccountService(IB2BAccountStore store, IHttpContextAccessor httpContextAccessor)
    {
        _store = store;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// Returns the account a user buys for, when it's on, or <see langword="null"/>.
    /// </summary>
    public async Task<B2BAccount> GetForUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        if (!_byUser.TryGetValue(userId, out var account))
        {
            account = await _store.FindByBuyerAsync(userId, cancellationToken);
            _byUser[userId] = account is { IsEnabled: true } ? account : null;
        }

        return _byUser[userId];
    }

    /// <summary>
    /// Returns the account an order belongs to, when it's on, and the buyer whose limits the order has, or nulls. The order
    /// itself decides, whoever pays it: the account it was placed for, else the one its buyer buys for, and only an order
    /// that has neither belongs to the account of its payer, and stays theirs only once they paid it
    /// (<see cref="IsOnlyForPayerAsync"/>). An order placed for an account that is off now has none. Its limits are those of the
    /// buyer who placed it, but an admin of the account who pays it needs nobody's approval. The buyer is <see langword="null"/>
    /// when neither the one who placed the order nor the payer buys for the account; its budget holds for the order then too.
    /// </summary>
    /// <param name="order">The order, or <see langword="null"/> when it isn't known.</param>
    /// <param name="payerId">The user id of who pays the order, or <see langword="null"/> for a guest.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<(B2BAccount Account, AccountBuyer Buyer)> GetForOrderAsync(Order order, string payerId, CancellationToken cancellationToken = default)
    {
        var account = string.IsNullOrEmpty(GetPlacedFor(order))
            ? await GetForUserAsync(order?.UserId, cancellationToken) ?? await GetForUserAsync(payerId, cancellationToken)
            : await _store.FindByIdAsync(order.AccountId, cancellationToken) is { IsEnabled: true } placedFor ? placedFor : null;

        if (account is null)
        {
            return (null, null);
        }

        var payer = account.FindBuyer(payerId);

        return (account, payer?.Role == AccountMemberRole.Admin ? payer : account.FindBuyer(order?.UserId) ?? payer);
    }

    /// <summary>
    /// Gives an order whose payment begins, or that is sent for approval, the account it belongs to. One that was placed for
    /// none has its payer's until someone else pays it (<see cref="Order.PayersAccount"/>). The caller made sure that no other
    /// payment of it may still go through. Returns whether it changed.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="account">The account <see cref="GetForOrderAsync"/> returned for it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> AssignAsync(Order order, B2BAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(account);

        // What another account's buyer left on it, such as that account's approval, never becomes this one's.
        var isReleased = Release(order, account);
        var isOnlyForPayer = await IsOnlyForPayerAsync(order, cancellationToken);

        if (isOnlyForPayer == order.PayersAccount is not null && IsOf(order, account))
        {
            return isReleased;
        }

        order.AccountId = account.AccountId;
        order.PayersAccount = isOnlyForPayer ? order.PayersAccount ?? new OrderPayersAccount { PurchaseOrderNumber = order.PurchaseOrderNumber } : null;

        return true;
    }

    /// <summary>
    /// Returns whether an order was placed for no account, so that it only has the one of whoever pays it.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> IsOnlyForPayerAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        return string.IsNullOrEmpty(GetPlacedFor(order)) && await GetForUserAsync(order.UserId, cancellationToken) is null;
    }

    /// <summary>
    /// Takes an unpaid order from the account that only began to pay it, or asked to, when it isn't the one of who pays it now:
    /// what it held, its approval and its purchase order number go too. Returns whether it did.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="account">The account of who pays it now, or <see langword="null"/>.</param>
    public static bool Release(Order order, B2BAccount account)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (!order.IsHeldForPayer() || IsOf(order, account))
        {
            return false;
        }

        order.LeaveAccount();

        return true;
    }

    /// <summary>
    /// Returns the approval an account was asked for or gave, or <see langword="null"/> when it was another account's.
    /// </summary>
    /// <param name="order">The order, or <see langword="null"/> when it isn't known.</param>
    /// <param name="account">The account.</param>
    public static OrderApproval GetApproval(Order order, B2BAccount account)
        => IsOf(order, account) ? order?.Approval : null;

    /// <summary>
    /// Returns whether another account was asked to approve that one of its buyers pays an order that was placed for none, or
    /// approved it. The order is then left to that account while it buys as a business, or to who it was for.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="account">The account of who pays it now.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<bool> IsLeftToAnotherAsync(Order order, B2BAccount account, CancellationToken cancellationToken = default)
        => order is { Approval.Status: OrderApprovalStatus.Pending or OrderApprovalStatus.Approved } &&
            order.IsHeldForPayer() &&
            !IsOf(order, account) &&
            await IsOnlyForPayerAsync(order, cancellationToken) &&
            await _store.FindByIdAsync(order.AccountId, cancellationToken) is { IsEnabled: true };

    /// <summary>
    /// Returns an order's purchase order number, without the one another account gave that only began to pay it.
    /// </summary>
    /// <param name="order">The order, or <see langword="null"/> when it isn't known.</param>
    /// <param name="account">The account.</param>
    public static string GetPurchaseOrderNumber(Order order, B2BAccount account)
        => IsOf(order, account) ? order?.PurchaseOrderNumber : order.GetOwnPurchaseOrderNumber();

    /// <summary>
    /// Returns whether an order has an account now, for good or while one of its buyers pays it.
    /// </summary>
    /// <param name="order">The order, or <see langword="null"/> when it isn't known.</param>
    /// <param name="account">The account.</param>
    public static bool IsOf(Order order, B2BAccount account)
        => string.Equals(order?.AccountId, account?.AccountId, StringComparison.Ordinal);

    private static string GetPlacedFor(Order order)
        => order.IsHeldForPayer() ? null : order?.AccountId;

    /// <summary>
    /// Returns the account the signed-in user buys for and the buyer they are, or nulls.
    /// </summary>
    public async Task<(B2BAccount Account, AccountBuyer Buyer)> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        var userId = _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var account = await GetForUserAsync(userId, cancellationToken);

        return (account, account?.FindBuyer(userId));
    }
}
