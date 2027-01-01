using CrestApps.OrchardCore.Orders.Core.Models;

namespace CrestApps.OrchardCore.Orders.Core.Services;

/// <summary>
/// What an order is apart from the account that only pays it (<see cref="Order.PayersAccount"/>): what its own buyer sees, and
/// what it goes back to.
/// </summary>
public static class OrderPayersAccountExtensions
{
    /// <summary>
    /// Returns whether the order is its account's only while one of that account's buyers pays it.
    /// </summary>
    /// <param name="order">The order.</param>
    public static bool IsHeldForPayer(this Order order)
        => order is { PayersAccount: not null, PaidUtc: null };

    /// <summary>
    /// Returns the approval the order waits for, got or was refused, or <see langword="null"/>. One that the payer's account
    /// was asked for is about that payer only, so it keeps nobody else from paying the order.
    /// </summary>
    /// <param name="order">The order.</param>
    public static OrderApproval GetOwnApproval(this Order order)
        => order.IsHeldForPayer() ? null : order?.Approval;

    /// <summary>
    /// Returns the order's purchase order number, without the one the payer's account gave it.
    /// </summary>
    /// <param name="order">The order.</param>
    public static string GetOwnPurchaseOrderNumber(this Order order)
        => order.IsHeldForPayer() ? order.PayersAccount.PurchaseOrderNumber : order?.PurchaseOrderNumber;

    /// <summary>
    /// Removes who asked for the order's approval, also as who made the invoice that came with asking.
    /// </summary>
    /// <param name="order">The order.</param>
    public static void ForgetWhoAsked(this Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        order.Approval?.RequestedBy = null;
        order.Approval?.RequestedByUserId = null;

        if (order.Invoice is { IsForApproval: true })
        {
            order.Invoice.CreatedBy = null;
        }
    }

    /// <summary>
    /// Takes the order, as it is paid, from an account that only meant to pay it when someone else did.
    /// </summary>
    /// <param name="order">The order.</param>
    public static void LeaveAccountPaidByAnother(this Order order)
    {
        if (order?.PayersAccount is { IsPaidByAnother: true })
        {
            order.LeaveAccount();
        }
    }

    /// <summary>
    /// Takes an order that isn't paid yet from its account, with what the account left on it: what it held, its approval and its
    /// purchase order number.
    /// </summary>
    /// <param name="order">The order.</param>
    public static void LeaveAccount(this Order order)
    {
        ArgumentNullException.ThrowIfNull(order);

        order.PurchaseOrderNumber = order.PayersAccount?.PurchaseOrderNumber;
        order.AccountId = null;
        order.PayersAccount = null;
        order.BudgetHold = null;
        order.Approval = null;
    }
}
