namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Chooses the rows of a run.
/// </summary>
public sealed class ImportLedgerQuery
{
    /// <summary>
    /// Gets or sets the run.
    /// </summary>
    public string RunId { get; set; }

    /// <summary>
    /// Gets or sets the kind of record, or <see langword="null"/> for every kind.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the outcome, or <see langword="null"/> for every outcome.
    /// </summary>
    public ImportOutcome? Outcome { get; set; }

    /// <summary>
    /// Gets or sets the code of the reason, or <see langword="null"/> for every reason.
    /// </summary>
    public string ReasonCode { get; set; }

    /// <summary>
    /// Gets or sets the codes of which the reason has to be one, or none for every reason.
    /// </summary>
    public IReadOnlyCollection<string> ReasonCodes { get; set; } = [];

    /// <summary>
    /// Gets or sets the group, such as the course, or <see langword="null"/> for every group.
    /// </summary>
    public string GroupId { get; set; }
}
