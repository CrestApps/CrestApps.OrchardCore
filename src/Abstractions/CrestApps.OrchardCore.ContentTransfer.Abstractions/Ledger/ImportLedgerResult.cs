using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// What a run did with one outside record, as it is handed to <see cref="IImportLedger.RecordAsync"/>.
/// </summary>
public sealed class ImportLedgerResult
{
    /// <summary>
    /// Gets the outside record. Its source is the run's.
    /// </summary>
    public ExternalRecordKey Key { get; init; }

    /// <summary>
    /// Gets what happened.
    /// </summary>
    public ImportOutcome Outcome { get; init; }

    /// <summary>
    /// Gets the record here, when there is one. When it is left empty, the record an earlier run wrote down stays.
    /// </summary>
    public RecordRef Target { get; init; }

    /// <summary>
    /// Gets a hash of the outside record's values, which tells a later run whether it changed. Leave it empty when the
    /// record was not carried: the hash of the values that were carried last stays, so a later run tries again.
    /// </summary>
    public string SourceHash { get; init; }

    /// <summary>
    /// Gets a version or a hash of the record here as the run left it, which tells a later run whether a person changed
    /// it since. When it is left empty, the earlier one stays.
    /// </summary>
    public string TargetVersion { get; init; }

    /// <summary>
    /// Gets why, for an outcome that needs a reason.
    /// </summary>
    public ImportReason Reason { get; init; }

    /// <summary>
    /// Gets the id, in the other system, of what the record belongs to in a report, such as its course.
    /// </summary>
    public string GroupId { get; init; }

    /// <summary>
    /// Gets a short text that helps a person recognize the record, such as an activity's title. A text that names
    /// somebody needs <see cref="PersonId"/>, so it is emptied when that person asks to be forgotten.
    /// </summary>
    public string Label { get; init; }

    /// <summary>
    /// Gets the id, in the other system, of the person the record is about. When it is left empty, the earlier one stays.
    /// </summary>
    public string PersonId { get; init; }

    /// <summary>
    /// Gets other names the other system has for the record, such as <c>context:57</c>, which
    /// <see cref="IImportLedger.FindByAliasAsync"/> finds it by. When it is left empty, the earlier ones stay. They never
    /// name a person.
    /// </summary>
    public IReadOnlyList<string> Aliases { get; init; }
}
