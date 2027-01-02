using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Drivers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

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

/// <summary>
/// Lists the notice of a stopped sign-in with the kinds of notifications a user can switch off.
/// </summary>
[Feature(EmailChannelConstants.Features.OAuth)]
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class OAuthNotificationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddNotificationType(
            EmailOAuthAlerts.NotificationType,
            LocalizationSource.Create<OAuthNotificationsStartup>("Email sign-in stopped"),
            type => type.Description = LocalizationSource.Create<OAuthNotificationsStartup>("When the OAuth sign-in of an email address you may manage stops working, so its mailbox is no longer read."));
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
