using CrestApps.OrchardCore.Checkout.MailingLists.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;

namespace CrestApps.OrchardCore.Checkout.MailingLists.Services;

/// <summary>
/// Finds the coupon a list's welcome codes are issued from.
/// </summary>
internal static class WelcomeCoupons
{
    /// <summary>
    /// Returns the coupon by its id, or, for a list deployed from another site where the coupon has another id, by its
    /// code. Returns <see langword="null"/> when there is neither.
    /// </summary>
    /// <param name="coupons">The coupon store.</param>
    /// <param name="settings">The list's welcome coupon.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    public static async Task<Coupon> FindAsync(ICouponStore coupons, MailingListWelcomeCoupon settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(coupons);
        ArgumentNullException.ThrowIfNull(settings);

        if (!string.IsNullOrWhiteSpace(settings.CouponId) && await coupons.FindByIdAsync(settings.CouponId, cancellationToken) is { } coupon)
        {
            return coupon;
        }

        return string.IsNullOrWhiteSpace(settings.CouponCode)
            ? null
            : await coupons.GetByCodeAsync(settings.CouponCode, cancellationToken);
    }
}
