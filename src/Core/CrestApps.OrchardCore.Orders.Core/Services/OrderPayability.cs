using CrestApps.OrchardCore.Orders.Core.Models;

namespace CrestApps.OrchardCore.Orders.Core.Services;

/// <summary>
/// Whether an order that was canceled may still be paid through a checkout started before.
/// </summary>
public static class OrderPayability
{
    /// <summary>
    /// Gets whether somebody decided the order ends: the store canceled it, its buyer turned the quote down, or its approver
    /// rejected it. An order that only its checkout ended, or that a newer one of the same cart replaced, is still what a
    /// payment of that checkout buys.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <returns><see langword="true"/> when no payment is taken for the order any more.</returns>
    public static bool IsClosed(Order order)
        => order is
        {
            Status: OrderStatus.Canceled,
            CancelReason: OrderCancelReason.CanceledByStore or OrderCancelReason.Declined or OrderCancelReason.Rejected,
        };
}
