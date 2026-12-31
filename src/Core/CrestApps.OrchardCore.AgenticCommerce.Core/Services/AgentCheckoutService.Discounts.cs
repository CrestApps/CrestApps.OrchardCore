using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// The discount codes of an agent checkout, which are applied to its store checkout on every request.
/// </summary>
public sealed partial class AgentCheckoutService
{
    // An agent sends every code with each change, so a code that stays keeps what the store said about it; one taken off
    // and given again is looked up again.
    private static void ReplaceDiscountCodes(AgentCheckout checkout, IEnumerable<string> codes)
    {
        checkout.DiscountCodes = NormalizeCodes(codes);
        checkout.UnrecognizedDiscountCodes = [.. (checkout.UnrecognizedDiscountCodes ?? []).Where(code => checkout.DiscountCodes.Contains(code, StringComparer.OrdinalIgnoreCase))];
    }

    // Returns why a code isn't on the checkout, or null when it is. Every request, a poll included, applies the codes
    // again, and each lookup of a wrong one counts against the buyer's tries, so it is looked up once. The agent is told how
    // to have it looked up again, such as once the store added the coupon.
    private async Task<string> ApplyCodeAsync(CheckoutCouponService coupons, AgentCheckout checkout, CheckoutFlow flow, string code, AgentCheckoutContext context)
    {
        checkout.UnrecognizedDiscountCodes ??= [];

        if (checkout.UnrecognizedDiscountCodes.Contains(code, StringComparer.OrdinalIgnoreCase))
        {
            return S["That code is not recognized. To try it again, take it off the checkout and add it again."];
        }

        var result = await coupons.TryApplyAsync(flow, code, context?.GetClientKey(checkout.ItemId));

        if (result.IsUnrecognized)
        {
            checkout.UnrecognizedDiscountCodes.Add(code);
        }

        return result.Error;
    }
}
