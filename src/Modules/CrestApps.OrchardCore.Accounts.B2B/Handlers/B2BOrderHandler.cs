using CrestApps.OrchardCore.Accounts.B2B.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;

namespace CrestApps.OrchardCore.Accounts.B2B.Handlers;

/// <summary>
/// Records the account an order is placed for, when its buyer buys for one, so the account sees it and pays it on its
/// terms.
/// </summary>
public sealed class B2BOrderHandler : OrderEventHandlerBase
{
    private readonly B2BAccountService _accounts;

    public B2BOrderHandler(B2BAccountService accounts)
    {
        _accounts = accounts;
    }

    public override async Task CreatedAsync(OrderCreatedContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var order = context.Order;

        if (string.IsNullOrEmpty(order.AccountId) && await _accounts.GetForUserAsync(order.UserId, cancellationToken) is { } account)
        {
            order.AccountId = account.AccountId;
        }
    }

    public override async Task UserChangedAsync(OrderUserChangedContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var order = context.Order;
        var account = await _accounts.GetForUserAsync(order.UserId, cancellationToken);

        // The account of who only pays the order, and its approval, don't depend on who it is for.
        if (account is null && order.IsHeldForPayer())
        {
            return;
        }

        var placedFor = account is null ? (await _accounts.GetForOrderAsync(order, payerId: null, cancellationToken)).Account : null;

        // The account's billing address takes the order as it is, and isn't told what the account said about it.
        if (IsSameEmail(placedFor?.BillingEmail, order))
        {
            order.Approval?.HidesReasonFromBuyer = true;

            return;
        }

        // A member can have an email they don't sign in with.
        if (placedFor?.Buyers.Any(buyer => IsSameEmail(buyer.Email, order)) == true)
        {
            account = placedFor;
        }

        if (!string.IsNullOrEmpty(order.AccountId) && !B2BAccountService.IsOf(order, account))
        {
            order.LeaveAccount();
        }

        order.AccountId = account?.AccountId;
        order.PayersAccount = null;

        // An approval is for the buyer whose limit the order was over. A colleague has limits of their own.
        order.Approval = null;
        order.BudgetHold = null;
    }

    private static bool IsSameEmail(string email, Order order)
        => !string.IsNullOrEmpty(email) && string.Equals(email.Trim(), order.CustomerEmail, StringComparison.OrdinalIgnoreCase);
}
