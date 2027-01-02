using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Finds the rows of a run and the entry of an outside record.
/// </summary>
public sealed class ImportLedgerEntryIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the id of the entry's document. Unlike the id of the index row, it stays the same when the entry is
    /// saved, so the rows of a run keep their order while it works.
    /// </summary>
    public long DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the hash of the outside record and, for a dry run, of the run. It is unique, so an outside record
    /// can't be written down twice.
    /// </summary>
    public string EntryKey { get; set; }

    /// <summary>
    /// Gets or sets the run that last looked at the record.
    /// </summary>
    public string RunId { get; set; }

    /// <summary>
    /// Gets or sets the other system.
    /// </summary>
    public string SourceSystem { get; set; }

    /// <summary>
    /// Gets or sets the kind of record in the other system.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the outcome.
    /// </summary>
    public ImportOutcome Outcome { get; set; }

    /// <summary>
    /// Gets or sets the code of the reason.
    /// </summary>
    public string ReasonCode { get; set; }

    /// <summary>
    /// Gets or sets the group, such as the course.
    /// </summary>
    public string GroupId { get; set; }

    /// <summary>
    /// Gets or sets the kind of the record here.
    /// </summary>
    public string TargetKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record here.
    /// </summary>
    public string TargetId { get; set; }

    /// <summary>
    /// Gets or sets the id, in the other system, of the person the record is about.
    /// </summary>
    public string PersonId { get; set; }

    /// <summary>
    /// Gets or sets whether the entry belongs to a dry run.
    /// </summary>
    public bool IsDryRun { get; set; }

    /// <summary>
    /// Gets or sets when a run last looked at the record.
    /// </summary>
    public DateTime ModifiedUtc { get; set; }
}
