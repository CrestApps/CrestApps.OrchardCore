using CrestApps.OrchardCore.Core.Http;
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
