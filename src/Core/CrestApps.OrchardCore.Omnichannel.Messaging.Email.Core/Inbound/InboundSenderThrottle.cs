using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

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
