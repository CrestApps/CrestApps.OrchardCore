using CrestApps.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// Holds each sending address to a number of RMM webhooks a minute (behind a proxy, set up Reverse Proxy so it is the
/// sender's address, not the proxy's). The feature depends on Rate Limits, so the limit always applies.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class RateLimitsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options.AddGroupRateLimit(
            RmmWebhookEndpoint.RateLimitGroup,
            RateLimitPartitionHelpers.CreateFixedWindowPerIpPolicy(RmmWebhookEndpoint.RateLimitGroup, RmmWebhookEndpoint.RequestsPerMinute, TimeSpan.FromMinutes(1))));
}
