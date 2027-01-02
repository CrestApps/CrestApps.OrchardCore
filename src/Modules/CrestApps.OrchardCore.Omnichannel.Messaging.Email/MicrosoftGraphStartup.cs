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
/// Registers Microsoft Graph as an inbound source: the source the mailbox poller reads, the change notifications
/// endpoint and its check of the client state.
/// </summary>
[Feature(EmailChannelConstants.Features.MicrosoftGraph)]
public sealed class MicrosoftGraphStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddEgressGuardedHttpClient(MicrosoftGraphInboundSource.GraphHttpClientName, client => client.Timeout = TimeSpan.FromSeconds(60));
        services.TryAddScoped<IEmailPushNotificationUrls, EmailPushNotificationUrls>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IEmailInboundSource, MicrosoftGraphInboundSource>());
        services.AddScoped<MicrosoftGraphNotifications>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IDisplayDriver<OmnichannelChannelEndpoint>, EmailPushSourceDisplayDriver>());
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.AddMicrosoftGraphNotificationEndpoint();
}
