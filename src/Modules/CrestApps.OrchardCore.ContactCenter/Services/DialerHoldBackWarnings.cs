using System.Collections.Concurrent;

namespace CrestApps.OrchardCore.ContactCenter.Services;

/// <summary>
/// Remembers when each campaign queue that isn't dialed was last warned about, so the log isn't flooded every minute.
/// </summary>
/// <remarks>
/// The times are kept in the memory of a server, which at worst writes a warning once on each server.
/// </remarks>
internal sealed class DialerHoldBackWarnings
{
    /// <summary>
    /// How long a queue's warning stays quiet before it is written again while the queue stays held back.
    /// </summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, DateTime> _lastUtc = new(StringComparer.Ordinal);

    /// <summary>
    /// Returns whether to warn about a queue now, and remembers it when so.
    /// </summary>
    /// <param name="queueId">The queue.</param>
    /// <param name="reason">Why the queue isn't dialed.</param>
    /// <param name="utcNow">The current time.</param>
    /// <returns><see langword="true"/> when the last warning is long enough ago.</returns>
    public bool ShouldWarn(string queueId, string reason, DateTime utcNow)
    {
        var key = $"{reason}:{queueId}";

        if (_lastUtc.TryGetValue(key, out var lastUtc) && utcNow - lastUtc < Interval)
        {
            return false;
        }

        _lastUtc[key] = utcNow;

        return true;
    }
}
