using YesSql;

namespace CrestApps.OrchardCore.YesSql.Core.Locking;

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
