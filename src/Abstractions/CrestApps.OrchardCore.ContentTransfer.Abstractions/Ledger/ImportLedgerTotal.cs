namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// How many records of a run share a kind, an outcome, a group and a reason.
/// </summary>
public sealed class ImportLedgerTotal
{
    /// <summary>
    /// Gets or sets the kind of record in the other system.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the outcome.
    /// </summary>
    public ImportOutcome Outcome { get; set; }

    /// <summary>
    /// Gets or sets the code of the reason, or <see langword="null"/> when there is none.
    /// </summary>
    public string ReasonCode { get; set; }

    /// <summary>
    /// Gets or sets the group, such as the course, or <see langword="null"/> when the records have none.
    /// </summary>
    public string GroupId { get; set; }

    /// <summary>
    /// Gets or sets how many records there are.
    /// </summary>
    public long Count { get; set; }
}
