namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The records of one batch: the batch header, the entries with their addenda, and the batch control.
/// </summary>
public sealed class AchBatch
{
    /// <summary>
    /// Gets or sets the batch header record (type 5).
    /// </summary>
    public AchBatchHeader Header { get; set; } = new();

    /// <summary>
    /// Gets or sets the entry detail records (type 6), offset entries included.
    /// </summary>
    public IList<AchEntryDetail> Entries { get; set; } = [];

    /// <summary>
    /// Gets or sets the batch control record (type 8).
    /// </summary>
    public AchBatchControl Control { get; set; } = new();
}
