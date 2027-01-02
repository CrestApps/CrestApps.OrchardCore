using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;

/// <summary>
/// Builds the addresses providers push notifications to.
/// </summary>
public interface IEmailPushNotificationUrls
{
    /// <summary>
    /// Builds the public address of a push endpoint on the site's base URL.
    /// </summary>
    /// <param name="route">The endpoint's route, relative to the tenant.</param>
    /// <param name="withKey">Whether the address carries the site's inbound webhook key, for providers that cannot sign
    /// their calls any other way the site can check.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The address, or <see langword="null"/> when the site has no base URL (or no webhook key, when asked).</returns>
    Task<string> GetUrlAsync(string route, bool withKey, CancellationToken cancellationToken = default);
}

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
