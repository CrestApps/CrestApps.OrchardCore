using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Reads one kind of content for the archive.
/// </summary>
internal interface IMoodleArchiveReader
{
    /// <summary>
    /// Gets the kind of records in the ledger.
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// Gets whether a source has any.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><see langword="true"/> if it may have some.</returns>
    bool CanRead(IMoodleRecordSource source);

    /// <summary>
    /// Reads the rows, each with the rows that belong to it.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The rows.</returns>
    IAsyncEnumerable<MoodleRecord> ReadAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes an item of a row.
    /// </summary>
    /// <param name="record">The row.</param>
    /// <param name="rows">The files and comments of the source.</param>
    /// <returns>The item.</returns>
    MoodleArchiveDraft Build(MoodleRecord record, MoodleArchiveRows rows);
}
