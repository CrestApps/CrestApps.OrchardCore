namespace CrestApps.OrchardCore.Records;

/// <summary>
/// Answers which record here an outside record is, from one place that knows it, such as the ledger of an import or the
/// mappings a person confirmed. Register it with
/// <see cref="RecordsServiceCollectionExtensions.AddExternalRecordSource{TSource}"/> and read every source through
/// <see cref="IExternalRecordLookup"/>.
/// </summary>
public interface IExternalRecordSource
{
    /// <summary>
    /// Gets when this source is asked: the lowest is asked first and its answer wins. A person's decision comes before
    /// (a negative order) what an import recorded (zero).
    /// </summary>
    int Order => 0;

    /// <summary>
    /// Finds the records here of outside records.
    /// </summary>
    /// <param name="keys">The outside records.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The records this source knows, by outside record. An unknown one is left out.</returns>
    Task<IReadOnlyDictionary<ExternalRecordKey, RecordRef>> FindAsync(IReadOnlyCollection<ExternalRecordKey> keys, CancellationToken cancellationToken = default);
}
