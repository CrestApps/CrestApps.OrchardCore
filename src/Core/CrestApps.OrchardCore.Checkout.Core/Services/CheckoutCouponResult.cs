namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// What came of putting a promotion code on a checkout.
/// </summary>
/// <param name="Error">Why the code isn't on the checkout, or <see langword="null"/> when it is.</param>
/// <param name="IsUnrecognized">Whether no coupon a buyer can type has the code. Each lookup of such a code counts against
/// whoever tries codes.</param>
public sealed record CheckoutCouponResult(string Error, bool IsUnrecognized = false)
{
    /// <summary>
    /// The code is on the checkout.
    /// </summary>
    public static readonly CheckoutCouponResult Applied = new(Error: null);
}
