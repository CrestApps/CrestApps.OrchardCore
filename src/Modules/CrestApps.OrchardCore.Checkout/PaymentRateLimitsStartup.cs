using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Checkout;

/// <summary>
/// Payment Rate Limits: Checkout's built-in group limits for Orchard Core's Rate Limits, and one JSON 429 body with a
/// Retry-After header for the routes they cover. They show read-only under Tools &gt; Rate Limits.
/// </summary>
[Feature(CheckoutConstants.Features.RateLimits)]
public sealed class PaymentRateLimitsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(CheckoutConstants.RateLimitGroups.Payment, 30, TimeSpan.FromMinutes(5), httpContext => GetPayerKey(httpContext, ClientNetworkKey.NetworkOnly))
            .AddClientGroupRateLimit(CheckoutConstants.RateLimitGroups.PaymentStatus, 60, TimeSpan.FromMinutes(1), httpContext => GetPayerKey(httpContext, ClientNetworkKey.From))
            .AddClientGroupRateLimit(CheckoutConstants.RateLimitGroups.Start, 30, TimeSpan.FromMinutes(10), httpContext => ClientNetworkKey.ForShopper(httpContext))
            .AddShopperGroupRateLimit(CheckoutConstants.RateLimitGroups.Checkout, 120, 1200, TimeSpan.FromMinutes(1), GetCheckoutPageKey)
            .AddShopperGroupRateLimit(CheckoutConstants.RateLimitGroups.Code, 20, 200, TimeSpan.FromMinutes(5), GetCodeKey)
            .AddJsonRejectionHandler(
                CheckoutConstants.RouteNames.BeginPayment,
                CheckoutConstants.RouteNames.PaymentStatus,
                "BeginCheckoutPayment",
                "CompleteCheckout",
                "ApplyCheckoutCode",
                "ApplyCheckoutGiftCard",
                "StartCheckout"));
    }

    // Behind a proxy whose forwarded address no one applied every buyer has the proxy's address, so counting by it let one
    // visitor use up everybody's payments. There a signed-in buyer counts by their account and a guest by the checkout the
    // route names, as the always-on limits do.
    private static string GetPayerKey(HttpContext httpContext, Func<HttpContext, string> getKey)
    {
        if (!ClientNetworkKey.IsUnappliedPrivateProxy(httpContext))
        {
            return getKey(httpContext);
        }

        if (httpContext.User?.Identity?.IsAuthenticated != true &&
            GetCheckoutId(httpContext) is { Length: > 0 } checkoutId)
        {
            return ClientNetworkKey.ForCheckout(httpContext, checkoutId);
        }

        return ClientNetworkKey.From(httpContext);
    }

    // The group also has a page whose route names no checkout, the one a transaction's pay link opens. Behind such a proxy
    // its guests count together, against the higher limit.
    private static string GetCheckoutPageKey(HttpContext httpContext)
        => string.IsNullOrEmpty(GetCheckoutId(httpContext))
            ? GetCodeKey(httpContext)
            : GetPayerKey(httpContext, ClientNetworkKey.From);

    // A signed-in shopper counts by their account and a guest by their network. Behind such a proxy the guests count
    // together, against the higher limit: the always-on limits on wrong codes count each of their checkouts by itself.
    private static string GetCodeKey(HttpContext httpContext)
        => ClientNetworkKey.ForShopperOrSharedNetwork(httpContext, signedInByUser: true);

    private static string GetCheckoutId(HttpContext httpContext)
        => (httpContext.GetRouteValue("sessionId") ?? httpContext.GetRouteValue("id"))?.ToString();
}
