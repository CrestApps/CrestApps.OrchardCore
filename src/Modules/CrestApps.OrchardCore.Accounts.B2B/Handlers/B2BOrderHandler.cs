using CrestApps.OrchardCore.Accounts.B2B.Services;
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

        // An email nobody signs in with can still be the account's, such as its billing address. Whoever reads it isn't told what
        // the account said about the order.
        if (string.IsNullOrEmpty(order.UserId) && !order.IsHeldForPayer() &&
            (await _accounts.GetForOrderAsync(order, payerId: null, cancellationToken)).Account is { } placedFor &&
            placedFor.Buyers.Select(buyer => buyer.Email).Append(placedFor.BillingEmail).Any(email => !string.IsNullOrEmpty(email) && string.Equals(email.Trim(), order.CustomerEmail, StringComparison.OrdinalIgnoreCase)))
        {
            order.Approval?.HidesReasonFromBuyer = true;

            return;
        }

        var account = await _accounts.GetForUserAsync(order.UserId, cancellationToken);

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
}
