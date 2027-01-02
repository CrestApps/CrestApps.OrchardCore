using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email;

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
