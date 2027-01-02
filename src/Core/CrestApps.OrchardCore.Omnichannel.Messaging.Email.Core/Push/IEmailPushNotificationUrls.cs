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
