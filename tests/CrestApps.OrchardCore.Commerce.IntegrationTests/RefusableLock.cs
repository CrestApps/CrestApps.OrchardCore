using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// The lock of a site on one server. A test can have it refuse keys, as a lock kept in Redis does while Redis can't be
/// reached.
/// </summary>
public sealed class RefusableLock : IDistributedLock
{
    private readonly LocalLock _lock = new(NullLogger<LocalLock>.Instance);

    /// <summary>
    /// Gets or sets which keys are refused, or <see langword="null"/> when none are.
    /// </summary>
    public Func<string, bool> Refuses { get; set; }

    public Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
        => _lock.AcquireLockAsync(key, expiration);

    public Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
        => Refuses?.Invoke(key) == true
            ? Task.FromResult<(ILocker, bool)>((null, false))
            : _lock.TryAcquireLockAsync(key, timeout, expiration);

    public Task<bool> IsLockAcquiredAsync(string key)
        => _lock.IsLockAcquiredAsync(key);
}
