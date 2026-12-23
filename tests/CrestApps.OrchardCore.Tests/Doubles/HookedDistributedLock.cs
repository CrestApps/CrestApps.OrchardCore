using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// The local lock, with a say before a key is taken: a test changes something while the lock is waited for, or refuses it as
/// if someone else held it for too long.
/// </summary>
internal sealed class HookedDistributedLock : IDistributedLock
{
    private readonly LocalLock _lock = new(NullLogger<LocalLock>.Instance);

    /// <summary>
    /// Gets or sets what runs before a key is taken. It returns <see langword="false"/> to refuse the key.
    /// </summary>
    public Func<string, Task<bool>> Acquiring { get; set; }

    public Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
        => _lock.AcquireLockAsync(key, expiration);

    public async Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
        => Acquiring is not null && !await Acquiring(key)
            ? (null, false)
            : await _lock.TryAcquireLockAsync(key, timeout, expiration);

    public Task<bool> IsLockAcquiredAsync(string key)
        => _lock.IsLockAcquiredAsync(key);
}
