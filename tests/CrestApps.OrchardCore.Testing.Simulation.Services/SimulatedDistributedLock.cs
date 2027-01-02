using CrestApps.OrchardCore.Testing.Simulation;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// The distributed lock of a simulation. All servers of a run share one instance, a lock expires by the virtual clock, and
/// taking one is a yield point, so that the scheduler can let another server be first.
/// </summary>
/// <remarks>
/// An actor of a <see cref="SimulationScheduler"/> waits in virtual time. Outside a schedule one event runs at a time, so
/// nobody else could release the lock: the wait then ends after <see cref="RealWait"/>, in real time, which is only long
/// enough for code that does two things at once.
/// </remarks>
public sealed class SimulatedDistributedLock : IDistributedLock, ILocalLock
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Held> _held = new(StringComparer.Ordinal);
    private readonly VirtualClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulatedDistributedLock"/> class.
    /// </summary>
    /// <param name="clock">The clock locks expire by.</param>
    public SimulatedDistributedLock(VirtualClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        _clock = clock;
    }

    /// <summary>
    /// Gets or sets how long a wait outside a schedule takes, in real time.
    /// </summary>
    public TimeSpan RealWait { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets the keys of the locks that are held and not expired.
    /// </summary>
    public IReadOnlyCollection<string> HeldKeys
    {
        get
        {
            lock (_gate)
            {
                return [.. _held.Where(item => !IsExpired(item.Value)).Select(item => item.Key).Order(StringComparer.Ordinal)];
            }
        }
    }

    /// <inheritdoc/>
    public async Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
    {
        var (locker, locked) = await TryAcquireLockAsync(key, TimeSpan.MaxValue, expiration);

        return locked ? locker : throw new TimeoutException($"The lock '{key}' is held, and nobody who could release it is running.");
    }

    /// <inheritdoc/>
    public async Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        await SimulationActor.YieldAsync($"lock:{key}");

        var started = _clock.GetUtcNow();
        var isScheduled = SimulationActor.Current is not null;

        while (true)
        {
            Task release;

            lock (_gate)
            {
                if (!_held.TryGetValue(key, out var held) || IsExpired(held))
                {
                    var mine = new Held(GetExpiry(expiration));
                    _held[key] = mine;

                    return (new Locker(this, key, mine), true);
                }

                release = held.Released.Task;
            }

            var remaining = timeout == TimeSpan.MaxValue ? timeout : timeout - (_clock.GetUtcNow() - started);

            if (remaining <= TimeSpan.Zero || !await IsReleasedAsync(key, release, remaining, isScheduled))
            {
                return (null, false);
            }
        }
    }

    /// <inheritdoc/>
    public Task<bool> IsLockAcquiredAsync(string key)
    {
        lock (_gate)
        {
            return Task.FromResult(_held.TryGetValue(key, out var held) && !IsExpired(held));
        }
    }

    private async Task<bool> IsReleasedAsync(string key, Task release, TimeSpan wait, bool isScheduled)
    {
        using var cancellation = new CancellationTokenSource();

        if (!isScheduled)
        {
            var isReleased = await Task.WhenAny(release, Task.Delay(wait < RealWait ? wait : RealWait, cancellation.Token)) == release;
            await cancellation.CancelAsync();

            return isReleased;
        }

        // The holder may never release it, because its server died: then it expires, at a moment only the clock knows.
        List<Task> ends = [release];
        DateTimeOffset? expiresAt;

        lock (_gate)
        {
            expiresAt = _held.GetValueOrDefault(key)?.ExpiresAt;
        }

        if (expiresAt is { } moment)
        {
            ends.Add(Task.Delay(moment - _clock.GetUtcNow(), _clock, cancellation.Token));
        }

        var timeout = wait == TimeSpan.MaxValue ? null : Task.Delay(wait, _clock, cancellation.Token);

        if (timeout is not null)
        {
            ends.Add(timeout);
        }

        var ended = await Task.WhenAny(ends);
        await cancellation.CancelAsync();

        return ended != timeout;
    }

    // A lock held for good is asked for with the longest time there is, which no moment can hold.
    private DateTimeOffset? GetExpiry(TimeSpan? expiration)
        => expiration is { } lifetime && lifetime < DateTimeOffset.MaxValue - _clock.GetUtcNow() ? _clock.GetUtcNow() + lifetime : null;

    private bool IsExpired(Held held)
        => held.ExpiresAt is { } expiresAt && expiresAt <= _clock.GetUtcNow();

    private void Release(string key, Held mine)
    {
        lock (_gate)
        {
            // A lock that expired may be somebody else's by now.
            if (_held.TryGetValue(key, out var held) && held == mine)
            {
                _held.Remove(key);
            }
        }

        mine.Released.TrySetResult();
    }

    private sealed class Held(DateTimeOffset? expiresAt)
    {
        public DateTimeOffset? ExpiresAt { get; } = expiresAt;

        public TaskCompletionSource Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Locker(SimulatedDistributedLock owner, string key, Held held) : ILocker
    {
        public ValueTask DisposeAsync()
        {
            Dispose();

            return ValueTask.CompletedTask;
        }

        public void Dispose()
            => owner.Release(key, held);
    }
}
