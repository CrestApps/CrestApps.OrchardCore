using System.Security.Cryptography;
using CrestApps.Core;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Workforce.Core.Services;

/// <summary>
/// The default <see cref="IWebPushService"/>. The site's VAPID key pair is made the first time it is asked for and
/// kept in the Workforce collection, its private key protected with data protection. A device's endpoint is where the
/// site posts notifications, so only a public HTTPS address of a known push service is accepted (the browsers' own,
/// <see cref="WebPushOptions.DefaultAllowedHosts"/>, unless <see cref="WebPushOptions.AllowedHosts"/> lists others or
/// <see cref="WebPushOptions.AllowAnyHost"/> is on), and a worker keeps at most <see cref="WebPushOptions.MaxSubscriptionsPerWorker"/>
/// devices: one more replaces the oldest. A worker's subscribes run one at a time, each committed before the next, so
/// parallel requests can't each find room under the cap; and a notification goes to the newest devices up to the cap
/// whose endpoints are still allowed, whatever is stored.
/// </summary>
internal sealed class DefaultWebPushService : IWebPushService
{
    private const string Purpose = "CrestApps.Workforce.WebPush";

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private readonly ISession _session;
    private readonly WebPushSubscriptionStore _store;
    private readonly IDataProtectionProvider _dataProtection;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;
    private readonly WebPushOptions _options;

    public DefaultWebPushService(ISession session, WebPushSubscriptionStore store, IDataProtectionProvider dataProtection, IDistributedLock distributedLock, IClock clock, IOptions<WebPushOptions> options)
    {
        _session = session;
        _store = store;
        _dataProtection = dataProtection;
        _distributedLock = distributedLock;
        _clock = clock;
        _options = options.Value;
    }

    /// <inheritdoc/>
    public int MaxDevicesPerWorker
        => Math.Max(1, _options.MaxSubscriptionsPerWorker);

    public async Task<string> GetPublicKeyAsync(CancellationToken cancellationToken = default)
    {
        // A site that lost its data protection keys can't sign a notification, so no device should be added with the public key
        // that is left. Reading it threw, and the worker's settings page didn't open (#1800).
        return await CanSendAsync(cancellationToken)
            ? (await GetKeysAsync(cancellationToken)).PublicKey
            : null;
    }

    // Whether the site can read its private key, or has yet to make one. The pair isn't replaced here: the keys may come back,
    // and every device has to be turned on again for a new pair.
    private async Task<bool> CanSendAsync(CancellationToken cancellationToken)
        => await FindKeysAsync(cancellationToken) is not { } keys || _dataProtection.CanUnprotectSetting(Purpose, keys.ProtectedPrivateKey);

    /// <summary>
    /// Returns the key pair, making it the first time.
    /// </summary>
    public async Task<(string PublicKey, string PrivateKey)> GetKeysAsync(CancellationToken cancellationToken = default)
    {
        var protector = _dataProtection.CreateProtector(Purpose);
        var keys = await FindKeysAsync(cancellationToken);

        if (keys is not null)
        {
            return (keys.PublicKey, protector.Unprotect(keys.ProtectedPrivateKey));
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = key.ExportParameters(true);
        var publicKey = PortalSecrets.Base64Url([0x04, .. parameters.Q.X, .. parameters.Q.Y]);
        var privateKey = PortalSecrets.Base64Url(parameters.D);

        await _session.SaveAsync(new WorkforcePushKeys { PublicKey = publicKey, ProtectedPrivateKey = protector.Protect(privateKey) }, collection: WorkforceConstants.CollectionName, cancellationToken: cancellationToken);

        // Saved now, so a second request at the same time reads this pair rather than making its own.
        await _session.FlushAsync(cancellationToken);

        return (publicKey, privateKey);
    }

    private Task<WorkforcePushKeys> FindKeysAsync(CancellationToken cancellationToken)
        => _session.Query<WorkforcePushKeys>(collection: WorkforceConstants.CollectionName).FirstOrDefaultAsync(cancellationToken);

    public async Task<WebPushSubscribeResult> SubscribeAsync(string workerId, string endpoint, string p256dh, string auth, string userAgent, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workerId);
        ArgumentException.ThrowIfNullOrEmpty(endpoint);

        if (!IsAllowedEndpoint(endpoint))
        {
            return null;
        }

        // The cap is read, then written: without one subscribe per worker at a time, committed before the lock goes,
        // parallel requests each saw room under it and all committed.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync($"CrestApps.Workforce.WebPush:{workerId}", _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return null;
        }

        await using (locker)
        {
            return await SubscribeLockedAsync(workerId, endpoint, p256dh, auth, userAgent, cancellationToken);
        }
    }

    private async Task<WebPushSubscribeResult> SubscribeLockedAsync(string workerId, string endpoint, string p256dh, string auth, string userAgent, CancellationToken cancellationToken)
    {
        var subscription = await _store.FindAsync(workerId, endpoint, cancellationToken);
        var isNew = subscription is null;

        // A device over the limit gets nothing until it is one of the newest, so turning it on again counts as adding it.
        var isAdded = isNew || Describe(await _store.ListAsync(workerId, cancellationToken))
            .Any(device => device.Status == WebPushDeviceStatus.OverLimit && device.Subscription.ItemId == subscription.ItemId);

        subscription ??= new WebPushSubscription
        {
            ItemId = UniqueId.GenerateId(),
            WorkerId = workerId,
            Endpoint = endpoint,
        };

        if (isAdded)
        {
            subscription.CreatedUtc = _clock.UtcNow;
        }

        subscription.P256dh = p256dh;
        subscription.Auth = auth;
        subscription.UserAgent = userAgent?.Length > 200 ? userAgent[..200] : userAgent;

        if (isNew)
        {
            await _store.CreateAsync(subscription, cancellationToken);
        }
        else
        {
            await _store.UpdateAsync(subscription, cancellationToken);
        }

        // Saved now, so a repeat of the same subscription finds this one.
        await _session.FlushAsync(cancellationToken);

        var replaced = isAdded
            ? await EvictOldestAsync(workerId, cancellationToken)
            : [];

        // Committed while the lock is held, so the next subscribe of this worker counts this one.
        await _session.SaveChangesAsync(cancellationToken);

        return new WebPushSubscribeResult(subscription, replaced);
    }

    /// <summary>
    /// The devices a notification goes to: the newest up to the cap whose endpoints are still allowed. Devices kept from
    /// before the cap, or from before the allowed push services were tightened, are skipped.
    /// </summary>
    /// <param name="subscriptions">The worker's devices.</param>
    internal IEnumerable<WebPushSubscription> Deliverable(IEnumerable<WebPushSubscription> subscriptions)
        => Describe(subscriptions)
            .Where(device => device.Status == WebPushDeviceStatus.Notified)
            .Select(device => device.Subscription);

    // The devices, newest first, with whether each gets notifications: the one rule for sending and for what a worker is shown.
    private IEnumerable<WebPushDevice> Describe(IEnumerable<WebPushSubscription> subscriptions)
        => subscriptions
            .OrderByDescending(item => item.CreatedUtc)
            .ThenByDescending(item => item.ItemId, StringComparer.Ordinal)
            .Select((item, index) => new WebPushDevice(item, GetStatus(item, index)));

    private WebPushDeviceStatus GetStatus(WebPushSubscription subscription, int index)
    {
        if (index >= MaxDevicesPerWorker)
        {
            return WebPushDeviceStatus.OverLimit;
        }

        return IsAllowedEndpoint(subscription.Endpoint)
            ? WebPushDeviceStatus.Notified
            : WebPushDeviceStatus.PushServiceNotAllowed;
    }

    /// <summary>
    /// Gets whether the site may post notifications to an endpoint: a public HTTPS address, never one on the site's own
    /// network, and one of the allowed push services when they are listed.
    /// </summary>
    internal bool IsAllowedEndpoint(string endpoint)
    {
        if (!EgressNetwork.IsAllowedUrl(endpoint, isDevelopment: false) ||
            !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        if (_options.AllowAnyHost)
        {
            return true;
        }

        // The browsers' push services unless the operator lists their own.
        var allowed = _options.AllowedHosts?.Where(host => !string.IsNullOrWhiteSpace(host)).ToArray() ?? [];

        if (allowed.Length == 0)
        {
            allowed = [.. WebPushOptions.DefaultAllowedHosts];
        }

        return allowed.Any(host => MatchesHost(uri.IdnHost, host.Trim()));
    }

    private static bool MatchesHost(string host, string allowed)
        => allowed.StartsWith("*.", StringComparison.Ordinal)
            ? host.EndsWith(allowed[1..], StringComparison.OrdinalIgnoreCase)
            : string.Equals(host, allowed, StringComparison.OrdinalIgnoreCase);

    // A worker keeps a few devices; the oldest goes when one more is added, so one worker can't turn a notification into
    // a flood of outbound requests.
    private async Task<IReadOnlyList<WebPushSubscription>> EvictOldestAsync(string workerId, CancellationToken cancellationToken)
    {
        WebPushSubscription[] oldest =
        [
            .. Describe(await _store.ListAsync(workerId, cancellationToken))
                .Where(device => device.Status == WebPushDeviceStatus.OverLimit)
                .Select(device => device.Subscription),
        ];

        if (oldest.Length == 0)
        {
            return oldest;
        }

        foreach (var subscription in oldest)
        {
            await _store.DeleteAsync(subscription, cancellationToken);
        }

        await _session.FlushAsync(cancellationToken);

        return oldest;
    }

    public async Task<bool> UnsubscribeAsync(string workerId, string endpoint, CancellationToken cancellationToken = default)
    {
        var subscription = await _store.FindAsync(workerId, endpoint, cancellationToken);

        if (subscription is null)
        {
            return false;
        }

        await _store.DeleteAsync(subscription, cancellationToken);

        return true;
    }

    public async Task<IReadOnlyList<WebPushDevice>> ListAsync(string workerId, CancellationToken cancellationToken = default)
    {
        var devices = Describe(await _store.ListAsync(workerId, cancellationToken));

        return await CanSendAsync(cancellationToken)
            ? [.. devices]
            : [.. devices.Select(device => device with { Status = WebPushDeviceStatus.SiteCannotSend })];
    }
}
