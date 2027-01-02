using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

/// <summary>
/// Holds each sending address to a number of Microsoft Graph and Gmail push notifications a minute (behind a proxy, set
/// up Reverse Proxy so it is the sender's address, not the proxy's). Both push features depend on Rate Limits, so the
/// limit always applies to them.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class EmailPushRateLimitsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<RateLimitsOptions>(options => options.AddGroupRateLimit(
            EmailPushEndpoints.RateLimitGroup,
            RateLimitPartitionHelpers.CreateFixedWindowPerIpPolicy(EmailPushEndpoints.RateLimitGroup, EmailPushEndpoints.RequestsPerMinute, TimeSpan.FromMinutes(1))));
}
