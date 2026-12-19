using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Drivers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

/// <summary>
/// Registers the OAuth 2.0 sign-in of email addresses: the providers, the token service, the refresh tokens in Orchard
/// Core Secrets, the app registrations from Data Connectors, the editor on the Email tab and the notice to administrators.
/// </summary>
[Feature(EmailChannelConstants.Features.OAuth)]
public sealed class OAuthStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<EmailOAuthAccessTokenCache>();
        services.AddHttpClient(EmailOAuthTokenService.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddScoped<IEmailOAuthProvider, MicrosoftEmailOAuthProvider>();
        services.AddScoped<IEmailOAuthProvider, GoogleEmailOAuthProvider>();
        services.AddScoped<IEmailOAuthAppCredentialsSource, DataConnectionEmailOAuthAppCredentialsSource>();
        services.AddScoped<IEmailOAuthRefreshTokenStore, SecretsEmailOAuthRefreshTokenStore>();
        services.AddScoped<IEmailOAuthTokenService, EmailOAuthTokenService>();
        services.AddScoped<IEmailOAuthAlerts, EmailOAuthAlerts>();
        services.AddDisplayDriver<OmnichannelChannelEndpoint, EmailOAuthDisplayDriver>();
    }
}

/// <summary>
/// Starts a workflow when an address's OAuth sign-in stops working.
/// </summary>
[Feature(EmailChannelConstants.Features.OAuth)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class OAuthWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddActivity<EmailSignInStoppedEvent, EmailEventDisplayDriver<EmailSignInStoppedEvent>>();
}

/// <summary>
/// Describes the OAuth sign-in's workflow event to CrestApps Recipes.
/// </summary>
[Feature(EmailChannelConstants.Features.OAuth)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class OAuthWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddWorkflowActivitySchema<EmailSignInStoppedEventSchema>();
}
