using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;

/// <summary>
/// The default <see cref="IInboundSenderThrottle"/>: a sliding window per address and sender, kept as a small record and
/// changed and committed under a lock of its own, so two nodes receiving the same sender's mail at once count both
/// emails.
/// </summary>
public sealed class InboundSenderThrottle : IInboundSenderThrottle
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private readonly IEmailInboundSenderWindowStore _windows;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="InboundSenderThrottle"/> class.
    /// </summary>
    /// <param name="windows">The store of the senders' windows.</param>
    /// <param name="distributedLock">The lock that keeps one change of a window at a time.</param>
    /// <param name="clock">The clock.</param>
    public InboundSenderThrottle(IEmailInboundSenderWindowStore windows, IDistributedLock distributedLock, IClock clock)
    {
        _windows = windows;
        _distributedLock = distributedLock;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<InboundSenderThrottleDecision> CheckAsync(OmnichannelChannelEndpoint address, EmailAddressSettings settings, string sender, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);

        var throttle = settings?.InboundThrottle;
        var normalized = EmailAddresses.Normalize(sender);

        if (throttle is null || !throttle.IsEnabled || string.IsNullOrEmpty(normalized) || string.IsNullOrEmpty(address.ItemId))
        {
            return InboundSenderThrottleDecision.NotThrottled;
        }

        var maxMessages = Math.Min(throttle.MaxMessages, EmailInboundThrottleSettings.MaxAllowed);
        var windowMinutes = Math.Min(throttle.WindowMinutes, EmailInboundThrottleSettings.MaxWindowMinutes);
        var id = WindowId(address.ItemId, normalized);

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync($"EmailInboundSender:{id}", _lockTimeout, _lockExpiration);

        if (!locked)
        {
            // The same sender's mail is being counted on another node right now. Holding this one back is the safe side
            // of a flood; a person can release it.
            return new InboundSenderThrottleDecision(true, maxMessages + 1, maxMessages, windowMinutes);
        }

        await using (locker)
        {
            var now = _clock.UtcNow;
            var since = now.AddMinutes(-windowMinutes);
            var window = await _windows.FindAsync(id, cancellationToken) ?? new EmailInboundSenderWindow
            {
                ItemId = id,
                AddressId = address.ItemId,
            };

            // Only the arrivals inside the window count; a sender who keeps sending is never kept for more than the limit
            // and one.
            var recent = window.ReceivedUtc
                .Where(received => received > since)
                .Append(now)
                .OrderBy(received => received)
                .ToList();

            var count = recent.Count;

            window.ReceivedUtc = recent.Count > maxMessages + 1
                ? recent.GetRange(recent.Count - (maxMessages + 1), maxMessages + 1)
                : recent;
            window.LastReceivedUtc = now;

            await _windows.SaveAsync(window, cancellationToken);

            return new InboundSenderThrottleDecision(count > maxMessages, count, maxMessages, windowMinutes);
        }
    }

    /// <summary>
    /// Makes the identifier of the window of a sender on an address: the address and a hash of the sender, so the record
    /// never stores the sender's address.
    /// </summary>
    /// <param name="addressId">The address's identifier.</param>
    /// <param name="normalizedSender">The sender, in its canonical form.</param>
    /// <returns>The identifier.</returns>
    public static string WindowId(string addressId, string normalizedSender)
        => $"{addressId}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedSender ?? string.Empty)))[..40]}";
}

/// <summary>
/// Keeps the senders' windows of the sender throttle.
/// </summary>
public interface IEmailInboundSenderWindowStore
{
    /// <summary>
    /// Finds a window.
    /// </summary>
    /// <param name="id">The window's identifier.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The window, or <see langword="null"/>.</returns>
    Task<EmailInboundSenderWindow> FindAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a window.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task SaveAsync(EmailInboundSenderWindow window, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the windows whose newest email arrived before a time, in one batch.
    /// </summary>
    /// <param name="beforeUtc">The time.</param>
    /// <param name="batchSize">The most windows deleted.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many were deleted.</returns>
    Task<int> DeleteOlderThanAsync(DateTime beforeUtc, int batchSize, CancellationToken cancellationToken = default);
}

/// <summary>
/// The default <see cref="IEmailInboundSenderWindowStore"/>, in the deliverability collection. A window is read and
/// written in a session of its own and committed at once, inside the caller's lock, so the next email of the sender
/// reads it on any node; the caller's unit of work is neither committed early nor detached by it.
/// </summary>
public sealed class EmailInboundSenderWindowStore : IEmailInboundSenderWindowStore, IAsyncDisposable
{
    private const string Collection = EmailChannelConstants.DeliverabilityCollectionName;

    private readonly ISession _session;
    private readonly IStore _store;
    private ISession _windowSession;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailInboundSenderWindowStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session of the unit of work, for the pruning.</param>
    /// <param name="store">The YesSql store, for the session each window is committed in.</param>
    public EmailInboundSenderWindowStore(ISession session, IStore store)
    {
        _session = session;
        _store = store;
    }

    /// <inheritdoc/>
    public async Task<EmailInboundSenderWindow> FindAsync(string id, CancellationToken cancellationToken = default)
        => await WindowSession().Query<EmailInboundSenderWindow, EmailInboundSenderWindowIndex>(index => index.ItemId == id, collection: Collection)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task SaveAsync(EmailInboundSenderWindow window, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(window);

        var session = WindowSession();

        await session.SaveAsync(window, collection: Collection, cancellationToken: cancellationToken);
        await session.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_windowSession is not null)
        {
            await _windowSession.DisposeAsync();
            _windowSession = null;
        }
    }

    private ISession WindowSession()
        => _windowSession ??= _store.CreateSession();

    /// <inheritdoc/>
    public async Task<int> DeleteOlderThanAsync(DateTime beforeUtc, int batchSize, CancellationToken cancellationToken = default)
    {
        var stale = await _session.Query<EmailInboundSenderWindow, EmailInboundSenderWindowIndex>(index => index.LastReceivedUtc < beforeUtc, collection: Collection)
            .Take(Math.Clamp(batchSize, 1, 500))
            .ListAsync(cancellationToken);

        var count = 0;

        foreach (var window in stale)
        {
            _session.Delete(window, Collection);
            count++;
        }

        return count;
    }
}
