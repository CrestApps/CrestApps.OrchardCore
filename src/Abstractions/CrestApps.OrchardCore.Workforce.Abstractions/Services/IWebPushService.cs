using CrestApps.OrchardCore.Workforce.Models;

namespace CrestApps.OrchardCore.Workforce.Services;

/// <summary>
/// Web push for the portal: the site's public key, and the devices workers turn push on for.
/// </summary>
public interface IWebPushService
{
    /// <summary>
    /// Gets how many devices one worker may have. Only the newest up to this number get notifications.
    /// </summary>
    int MaxDevicesPerWorker { get; }

    /// <summary>
    /// Returns the site's public VAPID key, making the key pair the first time.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>
    /// The public key, base64url-encoded, or <see langword="null"/> when the site can't send push notifications, because it lost
    /// the data protection keys the private key is protected with.
    /// </returns>
    Task<string> GetPublicKeyAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a device for a worker, or updates it when its endpoint is known. The site posts notifications to the endpoint,
    /// so an endpoint that isn't a public HTTPS address (or, when the site lists push services, one of theirs) is refused.
    /// A worker keeps a limited number of devices; adding one more replaces the oldest. A known device that is over the limit
    /// counts as added again, so turning it on makes it one of the newest.
    /// </summary>
    /// <param name="workerId">The worker.</param>
    /// <param name="endpoint">The push endpoint.</param>
    /// <param name="p256dh">The device's public key.</param>
    /// <param name="auth">The device's secret.</param>
    /// <param name="userAgent">The browser.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The subscription and the devices it replaced, or <see langword="null"/> when the endpoint is refused.</returns>
    Task<WebPushSubscribeResult> SubscribeAsync(string workerId, string endpoint, string p256dh, string auth, string userAgent, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a worker's device.
    /// </summary>
    /// <param name="workerId">The worker.</param>
    /// <param name="endpoint">The push endpoint.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether a device was removed.</returns>
    Task<bool> UnsubscribeAsync(string workerId, string endpoint, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists a worker's devices, newest first, each with whether it still gets notifications.
    /// </summary>
    /// <param name="workerId">The worker.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The devices.</returns>
    Task<IReadOnlyList<WebPushDevice>> ListAsync(string workerId, CancellationToken cancellationToken = default);
}
