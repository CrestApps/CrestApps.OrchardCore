using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;

/// <summary>
/// The default <see cref="IEmailPushNotificationUrls"/>: on the site's base URL only, since a provider can never reach
/// the address of the request an administrator happens to use.
/// </summary>
public sealed class EmailPushNotificationUrls : IEmailPushNotificationUrls
{
    private readonly ISiteService _siteService;
    private readonly IEmailSecretProtector _secretProtector;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailPushNotificationUrls"/> class.
    /// </summary>
    /// <param name="siteService">The site service.</param>
    /// <param name="secretProtector">The protector the webhook key is read with.</param>
    public EmailPushNotificationUrls(ISiteService siteService, IEmailSecretProtector secretProtector)
    {
        _siteService = siteService;
        _secretProtector = secretProtector;
    }

    /// <inheritdoc/>
    public async Task<string> GetUrlAsync(string route, bool withKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(route);

        var site = await _siteService.GetSiteSettingsAsync();

        if (string.IsNullOrWhiteSpace(site.BaseUrl) || !Uri.TryCreate(site.BaseUrl, UriKind.Absolute, out var baseUri))
        {
            return null;
        }

        var url = $"{baseUri.ToString().TrimEnd('/')}/{route}";

        if (!withKey)
        {
            return url;
        }

        var key = _secretProtector.Unprotect((await _siteService.GetSettingsAsync<EmailInboundSettings>()).WebhookKey);

        return string.IsNullOrEmpty(key) ? null : $"{url}?key={Uri.EscapeDataString(key)}";
    }
}
