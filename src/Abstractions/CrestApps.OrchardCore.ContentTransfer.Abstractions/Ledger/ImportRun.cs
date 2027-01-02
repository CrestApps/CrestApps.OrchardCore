using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// One run of an importer that brings records of another system here: what it read, where it stands and, once it ended,
/// its totals. What only one importer needs is kept in <c>Properties</c>.
/// </summary>
public sealed class ImportRun : CatalogItem
{
    /// <summary>
    /// Gets or sets the importer that runs it, such as <c>Moodle</c>, as its <see cref="IImportLedgerText"/> names it.
    /// </summary>
    public string Importer { get; set; }

    /// <summary>
    /// Gets or sets the other system, as in <see cref="Records.ExternalRecordKey.Source"/> of every record it writes down.
    /// </summary>
    public string SourceSystem { get; set; }

    /// <summary>
    /// Gets or sets the title people see, such as the address of the other system.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets whether the run only finds out what would happen and changes nothing.
    /// </summary>
    public bool IsDryRun { get; set; }

    /// <summary>
    /// Gets or sets where the run stands.
    /// </summary>
    public ImportRunStatus Status { get; set; }

    /// <summary>
    /// Gets or sets why the run stopped itself, when it did.
    /// </summary>
    public ImportReason StatusReason { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who started it.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets when it was asked for.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it began to work.
    /// </summary>
    public DateTime? StartedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ended.
    /// </summary>
    public DateTime? EndedUtc { get; set; }

    /// <summary>
    /// Gets or sets the titles of the groups its records belong to, such as the courses, by id.
    /// </summary>
    public IDictionary<string, string> Groups { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets or sets the totals as they were when the run ended. They stay as they are when a later run brings the same
    /// records up to date and when the rows of a dry run are deleted.
    /// </summary>
    public IList<ImportLedgerTotal> Totals { get; set; } = [];
}
