using CrestApps.OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.YesSql.Core.Locking;

/// <summary>
/// Runs a change of stored records under distributed locks, the one way recipe R11 allows: take the locks (all or
/// nothing, in a fixed order), read fresh copies of the records, make the change, commit the session, and only then
/// release the locks.
/// </summary>
/// <remarks>
/// <para>
/// Two mistakes this prevents. Saving after the lock is released (the session commits when the request ends) lets a
/// second caller take the lock and read the state before the first change is committed. Reading again inside the lock
/// returns the instance the session already tracks, as it was loaded before the lock, because YesSql hands back the
/// tracked instance for a document it has seen; <see cref="LockedChange.ReadFreshAsync{T}(Func{Task{T}}, string)"/>
/// detaches that copy first.
/// </para>
/// <para>
/// Before the change runs, the session's pending writes are flushed into its transaction, so detaching a tracked copy
/// never drops a save the caller queued. Everything the session holds is committed with the change. Observers are told
/// after this method returns, when the change is committed and the locks are released.
/// </para>
/// </remarks>
public static class LockedChanges
{
    /// <summary>
    /// Takes the locks, runs a change and commits the session before the locks are released.
    /// </summary>
    /// <typeparam name="T">The change's result.</typeparam>
    /// <param name="session">The session the change writes to.</param>
    /// <param name="locks">The lock service.</param>
    /// <param name="keys">The names of the locks, such as one per record the change touches.</param>
    /// <param name="timeout">How long to wait for each lock.</param>
    /// <param name="expiration">When each lock is released on its own, or <see langword="null"/> for never.</param>
    /// <param name="change">
    /// The change. It reads what it changes with <see cref="LockedChange.ReadFreshAsync{T}(Func{Task{T}}, string)"/>
    /// and queues its saves on the session. A change that refuses returns before it queues anything.
    /// </param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the locks were taken, and the change's result.</returns>
    public static async Task<LockedChangeResult<T>> ChangeLockedAsync<T>(
        this ISession session,
        IDistributedLock locks,
        IEnumerable<string> keys,
        TimeSpan timeout,
        TimeSpan? expiration,
        Func<LockedChange, Task<T>> change,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(locks);
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(change);

        await using var locker = await locks.LockAllAsync(keys, timeout, expiration);

        if (locker is null)
        {
            return default;
        }

        // The caller's queued writes go into the transaction now, so a copy detached below can't lose them.
        await session.FlushAsync(cancellationToken);

        var value = await change(new LockedChange(session));

        await session.SaveChangesAsync(cancellationToken);

        return new LockedChangeResult<T>(true, value);
    }
}

/// <summary>
/// The work of a change that runs under its locks.
/// </summary>
public sealed class LockedChange
{
    internal LockedChange(ISession session)
    {
        Session = session;
    }

    /// <summary>
    /// Gets the session the change writes to.
    /// </summary>
    public ISession Session { get; }

    /// <summary>
    /// Reads a record as the database holds it now: reads it, detaches the copy the session tracks (which may have been
    /// loaded before the lock was taken), and reads it again.
    /// </summary>
    /// <typeparam name="T">The record's type.</typeparam>
    /// <param name="read">How the record is read, such as a store's find.</param>
    /// <param name="collection">The record's YesSql collection, or <see langword="null"/> for the default one.</param>
    /// <returns>The fresh record, or <see langword="null"/> when there is none.</returns>
    public async Task<T> ReadFreshAsync<T>(Func<Task<T>> read, string collection = null)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(read);

        if (await read() is not { } tracked)
        {
            return null;
        }

        Session.Detach(tracked, collection);

        return await read();
    }

    /// <summary>
    /// Reads records as the database holds them now: reads them, detaches the copies the session tracks, and reads them
    /// again.
    /// </summary>
    /// <typeparam name="T">The records' type.</typeparam>
    /// <param name="read">How the records are read, such as a store's list.</param>
    /// <param name="collection">The records' YesSql collection, or <see langword="null"/> for the default one.</param>
    /// <returns>The fresh records.</returns>
    public async Task<IReadOnlyList<T>> ReadFreshListAsync<T>(Func<Task<IReadOnlyList<T>>> read, string collection = null)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(read);

        var tracked = await read();

        if (tracked.Count == 0)
        {
            return tracked;
        }

        foreach (var record in tracked)
        {
            Session.Detach(record, collection);
        }

        return await read();
    }
}

/// <summary>
/// The outcome of <see cref="LockedChanges.ChangeLockedAsync{T}"/>.
/// </summary>
/// <typeparam name="T">The change's result.</typeparam>
/// <param name="Locked">Whether the locks were taken and the change ran.</param>
/// <param name="Value">The change's result, or the default when the locks were busy.</param>
public readonly record struct LockedChangeResult<T>(bool Locked, T Value);
