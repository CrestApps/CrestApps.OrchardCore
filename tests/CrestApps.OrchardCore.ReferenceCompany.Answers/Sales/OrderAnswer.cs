namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// What is right about one order.
/// </summary>
/// <param name="Key">The order's key in the tables.</param>
/// <param name="Number">The order's number.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="Subtotal">The price of its lines.</param>
/// <param name="Discount">What its coupon took off.</param>
/// <param name="Total">What was to be paid.</param>
/// <param name="IsPaid">Whether it was paid, also when it was canceled and given back later.</param>
/// <param name="PaidByGiftCard">The part a gift card paid.</param>
/// <param name="Refunded">What was given back.</param>
public sealed record OrderAnswer(
    string Key,
    string Number,
    string Currency,
    decimal Subtotal,
    decimal Discount,
    decimal Total,
    bool IsPaid,
    decimal PaidByGiftCard,
    decimal Refunded)
{
    /// <summary>
    /// Gets what can still be given back.
    /// </summary>
    public decimal Refundable => IsPaid ? Total - Refunded : 0m;
}
