namespace CrestApps.OrchardCore.Records;

/// <summary>
/// Finds which record here an outside record is, over every <see cref="IExternalRecordSource"/>.
/// </summary>
public interface IExternalRecordLookup
{
    /// <summary>
    /// Finds the records here of outside records.
    /// </summary>
    /// <param name="keys">The outside records. Empty ones are ignored.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The records found, by outside record. An unknown one is left out.</returns>
    Task<IReadOnlyDictionary<ExternalRecordKey, RecordRef>> FindAsync(IReadOnlyCollection<ExternalRecordKey> keys, CancellationToken cancellationToken = default);
}
