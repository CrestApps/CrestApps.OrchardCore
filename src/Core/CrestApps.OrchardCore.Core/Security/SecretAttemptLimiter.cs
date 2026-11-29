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
/// Each count is read and written under a short distributed lock on its key, so tries sent at the same moment are all
/// counted. Call <see cref="TryBeginAttemptAsync"/> before checking the secret and <see cref="ResetAsync"/> after a right
/// one: a try is counted before it is checked, so a burst of tries sent together can't all be checked before the first
/// of them is counted. When the lock can't be taken, the limiter fails closed: the try is refused, or the person is
/// locked out.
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

        return IsLocked(state, _clock.UtcNow);
    }

    /// <summary>
    /// Begins a try before the secret is checked: refuses it when the person is locked out, else counts it as a wrong
    /// try until <see cref="ResetAsync"/> clears the count after a right one.
    /// </summary>
    /// <param name="scope">The kind of secret, prefixed by the module that owns it.</param>
    /// <param name="ownerId">The record the secret belongs to.</param>
    /// <param name="subject">Who is trying: a user id, or a visitor's IP address.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when the secret may be checked; <see langword="false"/> when the person is
    /// locked out, or the try could not be counted.</returns>
    public async Task<bool> TryBeginAttemptAsync(string scope, string ownerId, string subject, CancellationToken cancellationToken = default)
    {
        var key = Key(scope, ownerId, subject);
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockKey(key), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            // A try that can't be counted isn't checked: the lock is busy only under a flood of tries.
            return false;
        }

        await using (locker)
        {
            var now = _clock.UtcNow;
            var state = await ReadAsync(key, cancellationToken);

            if (IsLocked(state, now))
            {
                return false;
            }

            await CountAsync(key, state, now, cancellationToken);

            return true;
        }
    }

    /// <summary>
    /// Records a wrong try.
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
            await WriteAsync(key, new AttemptState { WindowStartUtc = now, Failures = MaxFailures, LockedUntilUtc = now + Window }, cancellationToken);

            return true;
        }

        await using (locker)
        {
            var state = await CountAsync(key, await ReadAsync(key, cancellationToken), now, cancellationToken);

            return state.LockedUntilUtc is not null;
        }
    }

    /// <summary>
    /// Clears someone's wrong tries after a right one.
    /// </summary>
    /// <param name="scope">The kind of secret, prefixed by the module that owns it.</param>
    /// <param name="ownerId">The record the secret belongs to.</param>
    /// <param name="subject">Who is trying: a user id, or a visitor's IP address.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public Task ResetAsync(string scope, string ownerId, string subject, CancellationToken cancellationToken = default)
        => _cache.RemoveAsync(Key(scope, ownerId, subject), cancellationToken);

    private static bool IsLocked(AttemptState state, DateTime now)
        => state?.LockedUntilUtc is { } until && now < until;

    // Adds a wrong try to the count, which starts again once its window or its lockout is over. Called under the lock.
    private async Task<AttemptState> CountAsync(string key, AttemptState state, DateTime now, CancellationToken cancellationToken)
    {
        if (state is null || now - state.WindowStartUtc > Window || (state.LockedUntilUtc is { } until && now >= until))
        {
            state = new AttemptState { WindowStartUtc = now };
        }

        state.Failures++;

        if (state.Failures >= MaxFailures)
        {
            state.LockedUntilUtc = now + Window;
        }

        await WriteAsync(key, state, cancellationToken);

        return state;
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
    }
}
