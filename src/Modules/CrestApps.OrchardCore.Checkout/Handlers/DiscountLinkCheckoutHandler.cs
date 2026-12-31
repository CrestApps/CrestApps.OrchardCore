using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.AspNetCore.Http;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Checkout.Handlers;

/// <summary>
/// Puts the code from a discount link or a referral link the buyer opened on each checkout they start, as if they had
/// typed it. Whether it applies is then decided as for any code.
/// </summary>
public sealed class DiscountLinkCheckoutHandler : CheckoutHandlerBase
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly SignedTokenService _tokens;
    private readonly CheckoutCouponService _couponService;

    public DiscountLinkCheckoutHandler(
        IHttpContextAccessor httpContextAccessor,
        SignedTokenService tokens,
        CheckoutCouponService couponService)
    {
        _httpContextAccessor = httpContextAccessor;
        _tokens = tokens;
        _couponService = couponService;
    }

    public override async Task ActivatingAsync(CheckoutFlowActivatingContext context)
    {
        var httpContext = _httpContextAccessor.HttpContext;
        var kept = httpContext?.Request.Cookies[CheckoutConstants.DiscountLinkCookieName];

        // A checkout that settles a balance takes no discount.
        if (string.IsNullOrWhiteSpace(kept) || context.Session.SettlesExistingBalance)
        {
            return;
        }

        var code = _tokens.Unprotect(CheckoutConstants.DiscountLinkCookieName, kept);

        // A link opened before codes were signed kept the code itself. It is looked up, and counted, as a typed one. A value
        // longer than any code is not one.
        if (code is null && kept.Length <= 64)
        {
            var client = ClientNetworkKey.ForShopperOrSharedNetwork(httpContext, ClientNetworkKey.ForCheckoutId(context.Session.SessionId));

            code = (await _couponService.FindCodeAsync(kept, client)).Coupon?.Code;
        }

        if (string.IsNullOrEmpty(code))
        {
            return;
        }

        if (!context.Session.TryGet<CheckoutCoupon>(out var applied))
        {
            applied = new CheckoutCoupon();
        }

        if (applied.Add(code))
        {
            context.Session.Put(applied);
        }
    }
}
