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
            .AddClientGroupRateLimit(CheckoutConstants.RateLimitGroups.Checkout, 120, TimeSpan.FromMinutes(1), httpContext => GetPayerKey(httpContext, ClientNetworkKey.From))
            .AddClientGroupRateLimit(CheckoutConstants.RateLimitGroups.Code, 20, TimeSpan.FromMinutes(5))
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
            (httpContext.GetRouteValue("sessionId") ?? httpContext.GetRouteValue("id"))?.ToString() is { Length: > 0 } checkoutId)
        {
            return ClientNetworkKey.ForCheckout(httpContext, checkoutId);
        }

        return ClientNetworkKey.From(httpContext);
    }
}
