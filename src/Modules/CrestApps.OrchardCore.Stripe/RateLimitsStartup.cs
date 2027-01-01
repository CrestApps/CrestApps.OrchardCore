using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Payments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Stripe;

/// <summary>
/// The built-in limit of the Stripe webhook, listed read-only under Tools &gt; Rate Limits.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options
            .AddClientGroupRateLimit(PaymentConstants.RateLimitGroups.Webhook, PaymentConstants.RateLimitGroups.WebhookRequestsPerMinute, TimeSpan.FromMinutes(1), networkOnly: true));
}
