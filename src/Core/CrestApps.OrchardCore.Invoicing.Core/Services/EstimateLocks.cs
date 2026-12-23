using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The lock every command on an estimate runs under. A module that decides something from where an estimate stands, such
/// as whether it can still be signed, takes it too. The lock isn't reentrant: release it before you run a command.
/// </summary>
public static class EstimateLocks
{
    private const string Prefix = "Invoicing:Estimate:";

    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _expiration = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Takes the lock of an estimate.
    /// </summary>
    /// <param name="distributedLock">The distributed lock.</param>
    /// <param name="estimateId">The estimate.</param>
    /// <returns>The lock, and whether it was taken.</returns>
    public static Task<(ILocker locker, bool locked)> TryAcquireAsync(IDistributedLock distributedLock, string estimateId)
    {
        ArgumentNullException.ThrowIfNull(distributedLock);
        ArgumentException.ThrowIfNullOrEmpty(estimateId);

        return distributedLock.TryAcquireLockAsync(Prefix + estimateId, _timeout, _expiration);
    }
}
