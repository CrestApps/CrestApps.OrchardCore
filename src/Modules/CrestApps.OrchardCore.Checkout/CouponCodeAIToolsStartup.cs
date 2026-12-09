using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.Checkout.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout;

/// <summary>
/// Registers the coupon code tools of the follow-up whenever the Checkout and AI features are on: issuing one code of a
/// coupon, which needs <c>ManageCoupons</c> as Commerce › Coupons and asks for approval because the code is a discount,
/// and the storefront's discount link for a code a shopper has, which anyone may use and is marked safe for anonymous
/// callers.
/// </summary>
[Feature(CheckoutConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class CouponCodeAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CouponCodeAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CouponCodeAIToolsStartup(IStringLocalizer<CouponCodeAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<IssueCouponCodeTool>(IssueCouponCodeTool.TheName)
            .WithTitle(S["Issue Coupon Code"])
            .WithDescription(S["Issues one new unique code of a coupon, with its discount and rules, to hand to one customer: it returns the code and the link that applies it at checkout. The code can be used once unless told otherwise. Not available for an automatic discount."])
            .WithCategory(S["Promotions"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<GetStoreDiscountLinkTool>(GetStoreDiscountLinkTool.TheName)
            .WithTitle(S["Get Store Discount Link"])
            .WithDescription(S["For a shopper, signed in or not: checks a discount code they have and returns the link that keeps it for their next checkout, so it is taken off without typing it."])
            .WithCategory(S["Commerce"])
            .Selectable();

        services.MarkAIToolAnonymousSafe(GetStoreDiscountLinkTool.TheName);
    }
}
