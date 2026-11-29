using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Limits how often someone may try a secret they type (an enrollment key, an access code, a link's password): after
/// <see cref="MaxFailures"/> wrong tries for one secret within <see cref="Window"/>, that person waits for the same
/// time. Each module names its secrets with a scope (such as <c>Learning:EnrollmentKey</c> or <c>Surveys:Password</c>),
/// the secret's owner (the record it belongs to) and the one trying (a user id, or a visitor's IP address). The state
/// is kept in the distributed cache, so every node of the tenant counts the same tries. A right try clears the count.
/// </summary>
/// <remarks>
/// <para>
/// Each count is read and written under a short distributed lock on its key, so tries sent at the same moment are all
/// counted. Call <see cref="BeginAttemptAsync"/> before checking the secret and <see cref="EndAttemptAsync"/> after.
/// </para>
/// <para>
/// Only a confirmed wrong try counts toward the lockout. A try being checked is held apart, and the wrong tries plus
/// the tries being checked may not pass <see cref="MaxFailures"/>, so a burst of guesses sent together gets no more
/// than that many checked. A try refused only because others are being checked is told
/// <see cref="SecretAttemptStatus.Busy"/>, never locked out: people sharing one address (a class behind one router)
/// who all type the right secret at once wait a moment at most. A try being checked is forgotten after
/// <see cref="InFlightExpiry"/>, so a request that dies before it ends its try holds nothing for long. When the lock
/// can't be taken, a try is refused as busy, and a wrong try that can't be counted locks the person out.
/// </para>
/// </remarks>
public sealed class SecretAttemptLimiter
{
    /// <summary>
    /// The wrong tries allowed within the window.
    /// </summary>
    public const int MaxFailures = 5;

    /// <summary>
    /// The window the wrong tries are counted in, and how long a locked-out person waits.
    /// </summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    /// <summary>
    /// How long a try being checked is held when its request never ends it.
    /// </summary>
    public static readonly TimeSpan InFlightExpiry = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(10);

    private readonly IDistributedCache _cache;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SecretAttemptLimiter"/> class.
    /// </summary>
    /// <param name="cache">The distributed cache, shared by every node of the tenant.</param>
    /// <param name="distributedLock">The lock that serializes the counting of one secret's tries by one person.</param>
    /// <param name="clock">The clock.</param>
    public SecretAttemptLimiter(IDistributedCache cache, IDistributedLock distributedLock, IClock clock)
    {
        _cache = cache;
        _distributedLock = distributedLock;
        _clock = clock;
    }

    /// <summary>
    /// Gets whether someone must wait before trying a secret again.
    /// </summary>
    /// <param name="scope">The kind of secret, prefixed by the module that owns it.</param>
    /// <param name="ownerId">The record the secret belongs to.</param>
    /// <param name="subject">Who is trying: a user id, or a visitor's IP address.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when locked out.</returns>
    public async Task<bool> IsLockedOutAsync(string scope, string ownerId, string subject, CancellationToken cancellationToken = default)
    {
        var state = await ReadAsync(Key(scope, ownerId, subject), cancellationToken);

        return state?.LockedUntilUtc is { } until && _clock.UtcNow < until;
    }

    /// <summary>
    /// Begins a try before the secret is checked. An allowed try is held as being checked until
    /// <see cref="EndAttemptAsync"/> ends it, or <see cref="InFlightExpiry"/> passes.
    /// </summary>
    /// <param name="scope">The kind of secret, prefixed by the module that owns it.</param>
    /// <param name="ownerId">The record the secret belongs to.</param>
    /// <param name="subject">Who is trying: a user id, or a visitor's IP address.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The try: allowed, locked out by confirmed wrong tries, or busy because enough tries are being checked
    /// (or the count couldn't be read).</returns>
    public async Task<SecretAttempt> BeginAttemptAsync(string scope, string ownerId, string subject, CancellationToken cancellationToken = default)
    {
        var key = Key(scope, ownerId, subject);
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockKey(key), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new SecretAttempt(SecretAttemptStatus.Busy, null);
        }

        await using (locker)
        {
            var now = _clock.UtcNow;
            var state = Prune(await ReadAsync(key, cancellationToken), now);

            if (state.LockedUntilUtc is not null)
            {
                return new SecretAttempt(SecretAttemptStatus.LockedOut, null);
            }

            if (state.Failures + state.InFlight.Count >= MaxFailures)
            {
                return new SecretAttempt(SecretAttemptStatus.Busy, null);
            }

            var id = Guid.NewGuid().ToString("N");
            state.InFlight[id] = now + InFlightExpiry;
            await WriteAsync(key, state, cancellationToken);

            return new SecretAttempt(SecretAttemptStatus.Allowed, id);
        }
    }

    /// <summary>
    /// Ends a try begun with <see cref="BeginAttemptAsync"/>: a right one clears the wrong tries, a wrong one counts.
    /// Other tries still being checked are kept. A try that wasn't allowed changes nothing.
    /// </summary>
    /// <param name="scope">The kind of secret, prefixed by the module that owns it.</param>
    /// <param name="ownerId">The record the secret belongs to.</param>
    /// <param name="subject">Who is trying: a user id, or a visitor's IP address.</param>
    /// <param name="attempt">The try.</param>
    /// <param name="succeeded">Whether the secret was right.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when this try locked the person out.</returns>
    public async Task<bool> EndAttemptAsync(string scope, string ownerId, string subject, SecretAttempt attempt, bool succeeded, CancellationToken cancellationToken = default)
    {
        if (!attempt.IsAllowed)
        {
            return false;
        }

        var key = Key(scope, ownerId, subject);
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockKey(key), _lockTimeout, _lockExpiration);

        if (!locked && !succeeded)
        {
            // A wrong try is worth one more wait: during a burst from one address the lock is busy only for a moment,
            // and a typo then shouldn't lock out everyone behind that address.
            (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockKey(key), _lockTimeout, _lockExpiration);
        }

        var now = _clock.UtcNow;

        if (!locked)
        {
            // A right try that can't be recorded leaves its entry to expire; a wrong one locks the person out rather
            // than going uncounted.
            return !succeeded && await LockOutAsync(key, now, cancellationToken);
        }

        await using (locker)
        {
            var state = Prune(await ReadAsync(key, cancellationToken), now);
            state.InFlight.Remove(attempt.Id ?? string.Empty);

            if (succeeded)
            {
                state.Failures = 0;
                state.LockedUntilUtc = null;
            }
            else
            {
                CountFailure(state, now);
            }

            if (state.Failures == 0 && state.InFlight.Count == 0)
            {
                await _cache.RemoveAsync(key, cancellationToken);
            }
            else
            {
                await WriteAsync(key, state, cancellationToken);
            }

            return state.LockedUntilUtc is not null;
        }
    }

    /// <summary>
    /// Records a wrong try that wasn't begun with <see cref="BeginAttemptAsync"/>.
    /// </summary>
    /// <param name="scope">The kind of secret, prefixed by the module that owns it.</param>
    /// <param name="ownerId">The record the secret belongs to.</param>
    /// <param name="subject">Who is trying: a user id, or a visitor's IP address.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when this try locked the person out.</returns>
    public async Task<bool> RecordFailureAsync(string scope, string ownerId, string subject, CancellationToken cancellationToken = default)
    {
        var key = Key(scope, ownerId, subject);
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockKey(key), _lockTimeout, _lockExpiration);
        var now = _clock.UtcNow;

        if (!locked)
        {
            // A wrong try that can't be counted locks the person out rather than going uncounted.
            return await LockOutAsync(key, now, cancellationToken);
        }

        await using (locker)
        {
            var state = Prune(await ReadAsync(key, cancellationToken), now);
            CountFailure(state, now);
            await WriteAsync(key, state, cancellationToken);

            return state.LockedUntilUtc is not null;
        }
    }

    /// <summary>
    /// Clears someone's wrong tries, and the tries being checked, at once.
    /// </summary>
    /// <param name="scope">The kind of secret, prefixed by the module that owns it.</param>
    /// <param name="ownerId">The record the secret belongs to.</param>
    /// <param name="subject">Who is trying: a user id, or a visitor's IP address.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public Task ResetAsync(string scope, string ownerId, string subject, CancellationToken cancellationToken = default)
        => _cache.RemoveAsync(Key(scope, ownerId, subject), cancellationToken);

    // Forgets what has run out: tries being checked past their expiry, and wrong tries once their window or the lockout
    // they caused is over.
    private static AttemptState Prune(AttemptState state, DateTime now)
    {
        state ??= new AttemptState();
        state.InFlight ??= new Dictionary<string, DateTime>(StringComparer.Ordinal);

        foreach (var expired in state.InFlight.Where(entry => entry.Value <= now).Select(entry => entry.Key).ToList())
        {
            state.InFlight.Remove(expired);
        }

        var over = state.LockedUntilUtc is { } until ? now >= until : now - state.WindowStartUtc > Window;

        if (over)
        {
            state.Failures = 0;
            state.LockedUntilUtc = null;
        }

        return state;
    }

    private static void CountFailure(AttemptState state, DateTime now)
    {
        if (state.Failures == 0)
        {
            state.WindowStartUtc = now;
        }

        state.Failures++;

        if (state.Failures >= MaxFailures)
        {
            state.LockedUntilUtc = now + Window;
        }
    }

    private async Task<bool> LockOutAsync(string key, DateTime now, CancellationToken cancellationToken)
    {
        await WriteAsync(key, new AttemptState { WindowStartUtc = now, Failures = MaxFailures, LockedUntilUtc = now + Window }, cancellationToken);

        return true;
    }

    private Task WriteAsync(string key, AttemptState state, CancellationToken cancellationToken)
        => _cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(state), new DistributedCacheEntryOptions { SlidingExpiration = Window * 4 }, cancellationToken);

    private async Task<AttemptState> ReadAsync(string key, CancellationToken cancellationToken)
    {
        var bytes = await _cache.GetAsync(key, cancellationToken);

        return bytes is null ? null : JsonSerializer.Deserialize<AttemptState>(bytes);
    }

    private static string Key(string scope, string ownerId, string subject)
        => "SecretAttempts:" + scope + ":" + ownerId + ":" + subject;

    private static string LockKey(string key)
        => key + ":Lock";

    private sealed class AttemptState
    {
        public int Failures { get; set; }

        public DateTime WindowStartUtc { get; set; }

        public DateTime? LockedUntilUtc { get; set; }

        public Dictionary<string, DateTime> InFlight { get; set; } = new(StringComparer.Ordinal);
    }
}
