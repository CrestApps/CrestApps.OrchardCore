using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Drivers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Endpoints;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

/// <summary>
/// Registers Gmail as an inbound source: the source the mailbox poller reads, the Pub/Sub push endpoint and its check.
/// </summary>
[Feature(EmailChannelConstants.Features.Gmail)]
public sealed class GmailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddEgressGuardedHttpClient(GmailInboundSource.GmailHttpClientName, client => client.Timeout = TimeSpan.FromSeconds(60));
        services.TryAddScoped<IEmailPushNotificationUrls, EmailPushNotificationUrls>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IEmailInboundSource, GmailInboundSource>());
        services.AddScoped<GmailPushNotifications>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IDisplayDriver<OmnichannelChannelEndpoint>, EmailPushSourceDisplayDriver>());
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddGmailPushEndpoint();
}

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
