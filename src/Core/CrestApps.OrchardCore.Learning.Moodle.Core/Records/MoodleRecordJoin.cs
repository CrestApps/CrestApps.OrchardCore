using System.Runtime.CompilerServices;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// Reads the rows of a table together with the rows of other tables that belong to them, without keeping a whole table
/// in memory.
/// </summary>
/// <remarks>
/// It reads the tables side by side, so the rows that belong to another row come in the order of those rows. A course
/// backup is written that way, and a package of a whole site is too.
/// </remarks>
public static class MoodleRecordJoin
{
    /// <summary>
    /// Reads the rows of a table, each with the rows that belong to it.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="table">The table.</param>
    /// <param name="children">The other tables, each with the column that has the id of the row it belongs to.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The rows.</returns>
    public static async IAsyncEnumerable<MoodleRecord> ReadWithChildrenAsync(
        this IMoodleRecordSource source,
        string table,
        IReadOnlyList<(string Table, string Column)> children,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        await foreach (var group in source.ReadGroupsAsync(table, record => record.Id, children, cancellationToken))
        {
            yield return group.Records[0].With(group.Children);
        }
    }

    /// <summary>
    /// Reads the rows of a table in groups, such as the answers to one survey, each group with the rows of other tables
    /// that belong to it.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="table">The table.</param>
    /// <param name="getKey">Gets what the rows of a group have in common. They come one after the other.</param>
    /// <param name="children">The other tables, each with the column that has the key of the group.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The groups.</returns>
    public static async IAsyncEnumerable<MoodleRecordGroup> ReadGroupsAsync(
        this IMoodleRecordSource source,
        string table,
        Func<MoodleRecord, string> getKey,
        IReadOnlyList<(string Table, string Column)> children,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(getKey);
        ArgumentNullException.ThrowIfNull(children);

        // The keys that are still to come. A row of another table with any other key belongs to nothing here.
        var awaited = new HashSet<string>(StringComparer.Ordinal);
        var done = new HashSet<string>(StringComparer.Ordinal);

        if (children.Count > 0)
        {
            await foreach (var record in source.ReadAsync(table, cancellationToken))
            {
                awaited.Add(getKey(record) ?? string.Empty);
            }
        }

        var cursors = children.Select(child => new Cursor(source.ReadAsync(child.Table, cancellationToken).GetAsyncEnumerator(cancellationToken), child.Column)).ToList();

        try
        {
            var records = new List<MoodleRecord>();
            string key = null;

            await foreach (var record in source.ReadAsync(table, cancellationToken))
            {
                var next = getKey(record) ?? string.Empty;

                if (records.Count > 0 && next != key)
                {
                    yield return await CompleteAsync(key, records, cursors, awaited, done);

                    records = [];
                }

                key = next;
                records.Add(record);
            }

            if (records.Count > 0)
            {
                yield return await CompleteAsync(key, records, cursors, awaited, done);
            }
        }
        finally
        {
            foreach (var cursor in cursors)
            {
                await cursor.Rows.DisposeAsync();
            }
        }
    }

    private static async Task<MoodleRecordGroup> CompleteAsync(string key, List<MoodleRecord> records, List<Cursor> cursors, HashSet<string> awaited, HashSet<string> done)
    {
        if (cursors.Count > 0 && !awaited.Remove(key))
        {
            throw new InvalidDataException($"The rows of the table '{records[0].Table}' that belong together ('{key}') are not written one after the other.");
        }

        done.Add(key);

        var children = new List<MoodleRecord>();

        foreach (var cursor in cursors)
        {
            await cursor.TakeAsync(key, awaited, done, children);
        }

        return new MoodleRecordGroup(key, records, children);
    }

    private sealed class Cursor
    {
        private readonly string _column;
        private bool _hasRow;
        private bool _isAtEnd;

        public Cursor(IAsyncEnumerator<MoodleRecord> rows, string column)
        {
            Rows = rows;
            _column = column;
        }

        public IAsyncEnumerator<MoodleRecord> Rows { get; }

        // Takes the rows of the key, and stops at the first row of one that is still to come.
        public async Task TakeAsync(string key, HashSet<string> awaited, HashSet<string> done, List<MoodleRecord> taken)
        {
            while (!_isAtEnd)
            {
                if (!_hasRow && !await Rows.MoveNextAsync())
                {
                    _isAtEnd = true;

                    return;
                }

                _hasRow = true;
                var owner = Rows.Current.Get(_column) ?? string.Empty;

                if (owner == key)
                {
                    taken.Add(Rows.Current);
                }
                else if (awaited.Contains(owner))
                {
                    return;
                }
                else if (done.Contains(owner))
                {
                    // Leaving it out would lose something without a word.
                    throw new InvalidDataException($"The table '{Rows.Current.Table}' is not written in the order of what its rows belong to ('{owner}').");
                }

                _hasRow = false;
            }
        }
    }
}
