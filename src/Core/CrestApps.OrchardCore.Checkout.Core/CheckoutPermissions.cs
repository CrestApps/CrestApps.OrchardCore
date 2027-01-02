using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Checkout.Core;

/// <summary>
/// The permissions exposed by the Checkout feature.
/// </summary>
public static class CheckoutPermissions
{
    /// <summary>
    /// The permission required to create, change, and delete coupon codes.
    /// </summary>
    /// <remarks>
    /// It is its own permission because a coupon is a standing instruction to charge customers less. Someone
    /// who can edit content should not thereby be able to publish a code that discounts every sale on the
    /// site.
    /// </remarks>
    public static readonly Permission ManageCoupons = new(
        "ManageCoupons",
        LocalizationSource.Create("Manage coupons", typeof(CheckoutPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// The permission required to change how the checkout works, under Settings › Commerce › Checkout.
    /// </summary>
    public static readonly Permission ManageCheckoutSettings = new(
        "ManageCheckoutSettings",
        LocalizationSource.Create("Manage checkout settings", typeof(CheckoutPermissions)));

    /// <summary>
    /// The permission a signed-in customer needs to manage the saved payment methods of the parties they pay for, such as
    /// the account they are a billing admin of: list them, add one, choose the default and remove one. Which parties they
    /// pay for is decided by the party's members, not by this permission.
    /// </summary>
    public static readonly Permission ManageOwnPaymentMethods = new(
        "ManageOwnPaymentMethods",
        LocalizationSource.Create("Manage the saved payment methods of the parties you pay for", typeof(CheckoutPermissions)));

    /// <summary>
    /// The permission required to pay with a test payment provider that runs beside the live ones, such as Stripe's test mode
    /// on a store that takes real cards.
    /// </summary>
    /// <remarks>
    /// Whoever holds it can complete a real order without paying for it, so it is security critical.
    /// </remarks>
    public static readonly Permission UseTestPaymentProviders = new(
        "UseTestPaymentProviders",
        LocalizationSource.Create("Use test payment providers", typeof(CheckoutPermissions)),
        isSecurityCritical: true);
}
