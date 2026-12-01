using CrestApps.OrchardCore.Core.Throttling;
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
            .AddClientGroupRateLimit(CheckoutConstants.RateLimitGroups.Payment, 30, TimeSpan.FromMinutes(5), networkOnly: true)
            .AddClientGroupRateLimit(CheckoutConstants.RateLimitGroups.PaymentStatus, 60, TimeSpan.FromMinutes(1))
            .AddClientGroupRateLimit(CheckoutConstants.RateLimitGroups.Start, 30, TimeSpan.FromMinutes(10), networkOnly: true)
            .AddClientGroupRateLimit(CheckoutConstants.RateLimitGroups.Checkout, 120, TimeSpan.FromMinutes(1))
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
}
