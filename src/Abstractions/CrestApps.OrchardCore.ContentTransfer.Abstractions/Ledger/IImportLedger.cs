using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// The account of an import: one outcome for every record of the other system. The report, the totals, a repeated run
/// and the old addresses all read it, so they can't disagree.
/// </summary>
public interface IImportLedger
{
    /// <summary>
    /// Writes down what a run did with a batch of outside records, in the current session. A record the run wrote down
    /// before is brought up to date, so a batch that is done again after a crash counts once.
    /// </summary>
    /// <param name="run">The run. A dry run writes entries of its own.</param>
    /// <param name="results">The outcomes, at most one for each outside record.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task.</returns>
    Task RecordAsync(ImportRun run, IReadOnlyCollection<ImportLedgerResult> results, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds what is known of outside records.
    /// </summary>
    /// <param name="keys">The outside records.</param>
    /// <param name="run">The run that asks. A dry run sees its own entries before those of the real runs; without a run,
    /// only the real ones are read.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The entries, by outside record. An unknown one is left out.</returns>
    Task<IReadOnlyDictionary<ExternalRecordKey, ImportLedgerEntry>> FindAsync(
        IReadOnlyCollection<ExternalRecordKey> keys,
        ImportRun run = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the record another name of it stands for, such as the one an old address has. Dry runs give no names.
    /// </summary>
    /// <param name="sourceSystem">The other system.</param>
    /// <param name="alias">The name, as <see cref="ImportLedgerResult.Aliases"/> gave it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entry written last, or <see langword="null"/>.</returns>
    Task<ImportLedgerEntry> FindByAliasAsync(string sourceSystem, string alias, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the outside records a record here came from, in the real runs.
    /// </summary>
    /// <param name="target">The record here.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The entries.</returns>
    Task<IReadOnlyList<ImportLedgerEntry>> FindByTargetAsync(RecordRef target, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the rows of a run in the database, by kind, outcome, reason and group.
    /// </summary>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The totals, by kind and outcome.</returns>
    Task<IReadOnlyList<ImportLedgerTotal>> GetTotalsAsync(string runId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns a page of the rows of a run, in the order they were first written down.
    /// </summary>
    /// <param name="query">Which rows.</param>
    /// <param name="skip">How many rows to skip.</param>
    /// <param name="take">How many rows to return.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>How many rows match, and the page of them.</returns>
    Task<(int Count, IReadOnlyList<ImportLedgerEntry> Items)> PageAsync(ImportLedgerQuery query, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads every row of a run a batch at a time, in a session of its own, so a download of a million rows holds only a
    /// few hundred in memory.
    /// </summary>
    /// <param name="query">Which rows.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rows.</returns>
    IAsyncEnumerable<ImportLedgerEntry> ReadAsync(ImportLedgerQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads what earlier runs brought of a kind and the other system does not have any more, in the order it was written
    /// down. Dry runs don't count.
    /// </summary>
    /// <param name="sourceSystem">The other system.</param>
    /// <param name="sourceKind">The kind of record.</param>
    /// <param name="runId">The run that looks. What it has written down is in the other system.</param>
    /// <param name="presentIds">The id of every record of the kind in the other system. They are read only when something
    /// may be missing.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries with a record here.</returns>
    IAsyncEnumerable<ImportLedgerEntry> ReadMissingAsync(string sourceSystem, string sourceKind, string runId, IAsyncEnumerable<string> presentIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes a new version of a record for the known one, after the import itself changed it once more. Nothing happens
    /// when the known version is another one, as a person changed the record before.
    /// </summary>
    /// <param name="key">The record in the other system.</param>
    /// <param name="knownVersion">The version before the change.</param>
    /// <param name="version">The version after it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that ends when the entry is changed.</returns>
    Task AcceptVersionAsync(ExternalRecordKey key, string knownVersion, string version, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds everything the ledger says about a person of another system, in every run and dry run.
    /// </summary>
    /// <param name="sourceSystem">The other system.</param>
    /// <param name="personId">The person's id there.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries.</returns>
    Task<IReadOnlyList<ImportLedgerEntry>> FindByPersonAsync(string sourceSystem, string personId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Empties the labels and the values of the reasons of everything the ledger says about a person. The ids, the
    /// outcomes and the codes stay, so the totals do too and a later run still knows the records.
    /// </summary>
    /// <param name="sourceSystem">The other system.</param>
    /// <param name="personId">The person's id there.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries that were emptied.</returns>
    Task<IReadOnlyList<ImportLedgerEntry>> ForgetPersonAsync(string sourceSystem, string personId, CancellationToken cancellationToken = default);
}
