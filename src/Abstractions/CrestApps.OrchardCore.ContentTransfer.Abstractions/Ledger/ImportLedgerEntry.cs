using CrestApps.Core.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// One record of another system and what became of it here. There is one entry for each outside record, which every run
/// brings up to date, and a dry run has entries of its own that never touch it.
/// </summary>
public sealed class ImportLedgerEntry : CatalogItem
{
    /// <summary>
    /// Gets or sets the other system, as in <see cref="ExternalRecordKey.Source"/>.
    /// </summary>
    public string SourceSystem { get; set; }

    /// <summary>
    /// Gets or sets the kind of record in the other system.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the record's id in the other system.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets the record here, which is empty when there is none.
    /// </summary>
    public RecordRef Target { get; set; }

    /// <summary>
    /// Gets or sets the hash of the outside record's values when it was last carried.
    /// </summary>
    public string SourceHash { get; set; }

    /// <summary>
    /// Gets or sets the version or hash of the record here as the import left it.
    /// </summary>
    public string TargetVersion { get; set; }

    /// <summary>
    /// Gets or sets what the last run did with the record.
    /// </summary>
    public ImportOutcome Outcome { get; set; }

    /// <summary>
    /// Gets or sets why, when the outcome needs a reason.
    /// </summary>
    public ImportReason Reason { get; set; }

    /// <summary>
    /// Gets or sets the id, in the other system, of what the record belongs to in a report, such as its course.
    /// </summary>
    public string GroupId { get; set; }

    /// <summary>
    /// Gets or sets a short text that helps a person recognize the record. When it names somebody,
    /// <see cref="PersonId"/> says who.
    /// </summary>
    public string Label { get; set; }

    /// <summary>
    /// Gets or sets the id, in the other system, of the person the record is about, or <see langword="null"/>.
    /// </summary>
    public string PersonId { get; set; }

    /// <summary>
    /// Gets or sets the run that last looked at the record.
    /// </summary>
    public string RunId { get; set; }

    /// <summary>
    /// Gets or sets whether the entry belongs to a dry run.
    /// </summary>
    public bool IsDryRun { get; set; }

    /// <summary>
    /// Gets or sets other names the other system has for the record.
    /// </summary>
    public IReadOnlyList<string> Aliases { get; set; }

    /// <summary>
    /// Gets or sets when a run first wrote the record down.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when a run last looked at the record.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }

    /// <summary>
    /// Gets the outside record.
    /// </summary>
    /// <returns>The key.</returns>
    public ExternalRecordKey GetKey()
        => new(SourceSystem, SourceKind, SourceId);
}
