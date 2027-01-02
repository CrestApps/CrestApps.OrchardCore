using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The run a carrier works for.
/// </summary>
public sealed class MoodleCarryContext
{
    private readonly IImportLedger _ledger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCarryContext"/> class.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="source">What the run reads.</param>
    /// <param name="answers">The answers the run uses.</param>
    /// <param name="ledger">The ledger.</param>
    public MoodleCarryContext(
        ImportRun run,
        IMoodleRecordSource source,
        MoodleAnswers answers,
        IImportLedger ledger)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(source);

        Run = run;
        Source = source;
        Answers = answers ?? new MoodleAnswers();
        _ledger = ledger;
    }

    /// <summary>
    /// Gets the run.
    /// </summary>
    public ImportRun Run { get; }

    /// <summary>
    /// Gets what the run reads.
    /// </summary>
    public IMoodleRecordSource Source { get; }

    /// <summary>
    /// Gets the id of the <see cref="MoodleSource"/> the records are read from.
    /// </summary>
    public string SourceId { get; init; }

    /// <summary>
    /// Gets whether the run compares. It asks what the real runs made of a record, never what it found itself.
    /// </summary>
    public bool IsComparison { get; init; }

    /// <summary>
    /// Gets the answers the run uses.
    /// </summary>
    public MoodleAnswers Answers { get; }

    /// <summary>
    /// Gets the key of a record in the ledger.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="id">The id in Moodle.</param>
    /// <returns>The key.</returns>
    public ExternalRecordKey GetKey(string kind, string id)
        => new(Run.SourceSystem, kind, id);

    /// <summary>
    /// Finds what is known of records, by their ids in Moodle. A dry run also finds what it would have made before.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="ids">The ids. Empty ones are left out.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries by id.</returns>
    public async Task<IReadOnlyDictionary<string, ImportLedgerEntry>> FindAsync(string kind, IEnumerable<string> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var keys = ids
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .Select(id => GetKey(kind, id))
            .ToList();

        return (await _ledger.FindAsync(keys, IsComparison ? null : Run, cancellationToken))
            .ToDictionary(pair => pair.Key.Id, pair => pair.Value, StringComparer.Ordinal);
    }

    /// <summary>
    /// Finds the records here that records of Moodle became, by their ids in Moodle.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="ids">The ids.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>
    /// The records here. One that was not carried is left out, and one a dry run would have made has an empty id.
    /// </returns>
    public async Task<IReadOnlyDictionary<string, RecordRef>> FindTargetsAsync(string kind, IEnumerable<string> ids, CancellationToken cancellationToken = default)
        => (await FindAsync(kind, ids, cancellationToken))
            .Where(pair => pair.Value.Outcome.IsCarried())
            .ToDictionary(pair => pair.Key, pair => pair.Value.Target, StringComparer.Ordinal);

    /// <summary>
    /// Takes the version a record has after the run changed it once more for the known one, so the next run does not take
    /// it for a change of a person.
    /// </summary>
    /// <param name="kind">The kind of the record, one of <see cref="MoodleTables"/>.</param>
    /// <param name="id">The id in Moodle.</param>
    /// <param name="knownVersion">The version before.</param>
    /// <param name="version">The version after.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that ends when the ledger knows it.</returns>
    public Task AcceptVersionAsync(string kind, string id, string knownVersion, string version, CancellationToken cancellationToken = default)
        => _ledger.AcceptVersionAsync(GetKey(kind, id), knownVersion, version, cancellationToken);

    /// <summary>
    /// Says on a plan that what its record belongs to was not brought, when it was not.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="parents">What the parents became, as <see cref="FindTargetsAsync"/> gives it.</param>
    /// <param name="parentId">The id of the parent in Moodle.</param>
    /// <param name="reason">The reason to give.</param>
    /// <param name="target">What the parent became. It is empty in a dry run that would make it.</param>
    /// <returns><see langword="true"/> when the parent was brought.</returns>
    public static bool HasParent(MoodleCarryPlan plan, IReadOnlyDictionary<string, RecordRef> parents, string parentId, string reason, out RecordRef target)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(parents);

        if (!string.IsNullOrEmpty(parentId) && parents.TryGetValue(parentId, out target))
        {
            return true;
        }

        target = default;
        plan.Skip(reason);

        return false;
    }

    /// <summary>
    /// Reads what this run wrote down about every record of a kind.
    /// </summary>
    /// <param name="kind">The kind of record.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries.</returns>
    public IAsyncEnumerable<ImportLedgerEntry> ReadOutcomesAsync(string kind, CancellationToken cancellationToken = default)
        => _ledger.ReadAsync(new ImportLedgerQuery { RunId = Run.ItemId, SourceKind = kind }, cancellationToken);
}
