using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Products.Core.Models;

namespace CrestApps.OrchardCore.Orders.Core.Services;

/// <summary>
/// What a buyer can still send back: the goods of a paid order, within the return window, less what earlier returns
/// already cover.
/// </summary>
public static class OrderReturnPolicy
{
    /// <summary>
    /// Gets the units of each line, by line id, that can still be returned.
    /// </summary>
    public static IReadOnlyDictionary<string, int> GetReturnable(Order order, IEnumerable<OrderReturn> returns)
    {
        ArgumentNullException.ThrowIfNull(order);

        var taken = (returns ?? [])
            .Where(orderReturn => orderReturn.IsActive)
            .SelectMany(orderReturn => orderReturn.Lines)
            .GroupBy(line => line.LineId)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.Quantity), StringComparer.Ordinal);

        // Downloads and services have nothing to send back.
        return order.Lines
            .Where(line => line.ProductType is ProductType.Good or ProductType.Undefined)
            .Select(line => (line.LineId, Left: line.Quantity - taken.GetValueOrDefault(line.LineId)))
            .Where(entry => entry.Left > 0)
            .ToDictionary(entry => entry.LineId, entry => entry.Left, StringComparer.Ordinal);
    }

    /// <summary>
    /// Returns whether the order's buyer can still ask to return items: a paid order within the window.
    /// </summary>
    public static bool IsOpen(Order order, ReturnSettings settings, DateTime utcNow)
        => order is { Status: OrderStatus.Paid, PaidUtc: { } paid } &&
            paid.AddDays(Math.Max(0, settings?.WindowDays ?? 0)) >= utcNow;

    /// <summary>
    /// Gets what the returned units were paid, before tax and shipping: each line's price per unit.
    /// </summary>
    public static decimal GetItemsValue(OrderReturn orderReturn)
        => orderReturn.Lines.Sum(line => line.UnitPrice * line.Quantity);

    /// <summary>
    /// Gets the refund to suggest for a return: what its items were paid, less what was already refunded for it, up to
    /// what the order can still refund.
    /// </summary>
    /// <param name="orderReturn">The return.</param>
    /// <param name="refundable">What can still be refunded for the return's order.</param>
    public static decimal GetSuggestedRefund(OrderReturn orderReturn, decimal refundable)
        => Math.Min(refundable, Math.Max(0m, GetItemsValue(orderReturn) - orderReturn.RefundedAmount));

    /// <summary>
    /// Returns whether the store can still decline a return: one it hasn't received, and that nothing was refunded for.
    /// A declined return frees its items to be returned again, so money that went back for them would go back twice.
    /// </summary>
    /// <param name="orderReturn">The return.</param>
    public static bool CanDecline(OrderReturn orderReturn)
        => orderReturn.Status is OrderReturnStatus.Requested or OrderReturnStatus.Approved && orderReturn.RefundedAmount <= 0m;

    /// <summary>
    /// Gets what one unit of an order line was paid, add-ons, line discounts and the line's part of the order's discounts
    /// (such as a coupon) included, rounded to the currency's precision.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="line">The order line.</param>
    public static decimal UnitPriceOf(Order order, OrderLine line)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(line);

        return line.Quantity > 0
            ? Money.Round(Math.Max(0m, line.LineTotal - (line.DiscountShare ?? ShareOfDiscounts(order, line))) / line.Quantity, order.Currency)
            : line.UnitPrice;
    }

    // An order paid before its lines kept their part of the discounts: it is in proportion to each line's total. A discount of
    // the shipping took nothing off the goods.
    private static decimal ShareOfDiscounts(Order order, OrderLine line)
    {
        var discounts = (order.Discounts ?? []).Where(discount => discount.Target == DiscountTarget.OneTime).Sum(discount => discount.Amount);
        var total = order.Lines.Where(entry => !entry.ExcludeFromDiscounts).Sum(entry => entry.LineTotal);

        return discounts <= 0m || total <= 0m || line.ExcludeFromDiscounts ? 0m : Math.Min(line.LineTotal, discounts * line.LineTotal / total);
    }
}
