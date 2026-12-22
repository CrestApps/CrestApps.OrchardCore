using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Tells which records of follow-ups were deleted, as the <see cref="IRecordSource"/> of their kind answers it.
/// </summary>
/// <remarks>
/// A source leaves out the ids it doesn't find, whoever asks, which is not the same as a record a person may not see. Of
/// a kind without a source nothing is known, so its records count as there.
/// </remarks>
public sealed class FollowUpRecords
{
    private readonly IRecordDirectory _records;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpRecords"/> class.
    /// </summary>
    /// <param name="records">The record directory.</param>
    public FollowUpRecords(IRecordDirectory records)
    {
        _records = records;
    }

    /// <summary>
    /// Gets whether a record was deleted.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether it was.</returns>
    public async Task<bool> IsDeletedAsync(RecordRef record, CancellationToken cancellationToken = default)
        => (await GetDeletedAsync([record], cancellationToken)).Count > 0;

    /// <summary>
    /// Gets the records, among many, that were deleted.
    /// </summary>
    /// <param name="records">The records.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The deleted records.</returns>
    public async Task<IReadOnlySet<RecordRef>> GetDeletedAsync(IEnumerable<RecordRef> records, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);

        var deleted = records.Where(record => !record.IsEmpty && _records.GetSource(record.Kind) is not null).ToHashSet();

        if (deleted.Count > 0)
        {
            deleted.ExceptWith((await _records.GetSummariesAsync(deleted, cancellationToken)).Keys);
        }

        return deleted;
    }
}
