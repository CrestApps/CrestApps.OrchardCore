using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Drivers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

/// <summary>
/// Registers the OAuth 2.0 sign-in of email addresses: the providers, the token service, the refresh tokens in Orchard
/// Core Secrets, the app registrations from Data Connectors, the editor on the Email tab and the notice to the people who
/// manage the address.
/// </summary>
[Feature(EmailChannelConstants.Features.OAuth)]
public sealed class OAuthStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // The sign-in in progress travels in a signed, short-lived token.
        services.AddSignedLinks();
        services.AddOAuthRefreshTokens();
        services.AddEgressGuardedHttpClient(EmailOAuthTokenService.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<IEmailOAuthProvider, MicrosoftEmailOAuthProvider>();
        services.AddScoped<IEmailOAuthProvider, GoogleEmailOAuthProvider>();
        services.AddScoped<IEmailOAuthAppCredentialsSource, DataConnectionEmailOAuthAppCredentialsSource>();
        services.AddScoped<IEmailOAuthTokenService, EmailOAuthTokenService>();
        services.AddScoped<IEmailOAuthAlerts, EmailOAuthAlerts>();
        services.AddDisplayDriver<OmnichannelChannelEndpoint, EmailOAuthDisplayDriver>();
    }
}
