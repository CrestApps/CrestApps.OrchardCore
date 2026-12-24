using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// The lock every change of a mailing list member takes, keyed by the list and the address, so two changes of one
/// member (a sign-up and a confirmation, an unsubscribe and a provider's push) never interleave. The member service
/// and the sync processor take the same lock.
/// </summary>
internal static class MailingListMemberLocks
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _expiration = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Takes the lock of one or more addresses of a list, always in the same order, so two changes that need the same
    /// two addresses (an address change, and a sign-up of the new address) can't each hold one and wait for the other.
    /// </summary>
    /// <param name="locks">The distributed lock.</param>
    /// <param name="listId">The list.</param>
    /// <param name="normalizedEmails">The normalized addresses; empty and repeated ones are skipped.</param>
    /// <returns>The locks, released together.</returns>
    /// <exception cref="TimeoutException">Another change of one of the members is running.</exception>
    internal static async Task<IAsyncDisposable> AcquireAsync(IDistributedLock locks, string listId, params string[] normalizedEmails)
    {
        ArgumentNullException.ThrowIfNull(locks);

        var keys = normalizedEmails
            .Where(email => !string.IsNullOrEmpty(email))
            .Select(email => MailingListMemberChanges.LockKey(listId, email))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var held = new Held();

        try
        {
            foreach (var key in keys)
            {
                var (locker, locked) = await locks.TryAcquireLockAsync(key, _timeout, _expiration);

                if (!locked)
                {
                    throw new TimeoutException("Another change of the same mailing list member is running; try again.");
                }

                held.Add(locker);
            }
        }
        catch
        {
            await held.DisposeAsync();

            throw;
        }

        return held;
    }

    private sealed class Held : IAsyncDisposable
    {
        private readonly List<IAsyncDisposable> _lockers = [];

        public void Add(IAsyncDisposable locker)
            => _lockers.Add(locker);

        public async ValueTask DisposeAsync()
        {
            // Released in the reverse order they were taken.
            for (var index = _lockers.Count - 1; index >= 0; index--)
            {
                await _lockers[index].DisposeAsync();
            }

            _lockers.Clear();
        }
    }
}
