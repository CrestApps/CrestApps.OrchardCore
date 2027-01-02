using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Answers which record here an outside record is from what the real runs wrote down.
/// </summary>
public sealed class ImportLedgerRecordSource : IExternalRecordSource
{
    private readonly IImportLedger _ledger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportLedgerRecordSource"/> class.
    /// </summary>
    /// <param name="ledger">The ledger.</param>
    public ImportLedgerRecordSource(IImportLedger ledger)
    {
        _ledger = ledger;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<ExternalRecordKey, RecordRef>> FindAsync(IReadOnlyCollection<ExternalRecordKey> keys, CancellationToken cancellationToken = default)
        => (await _ledger.FindAsync(keys, cancellationToken: cancellationToken))
            .Where(pair => !pair.Value.Target.IsEmpty)
            .ToDictionary(pair => pair.Key, pair => pair.Value.Target);
}
