namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The records of a Nacha file: the file header, the batches and the file control.
/// </summary>
public sealed class AchFile
{
    /// <summary>
    /// Gets or sets the file header record (type 1).
    /// </summary>
    public AchFileHeader Header { get; set; } = new();

    /// <summary>
    /// Gets or sets the batches.
    /// </summary>
    public IList<AchBatch> Batches { get; set; } = [];

    /// <summary>
    /// Gets or sets the file control record (type 9).
    /// </summary>
    public AchFileControl Control { get; set; } = new();
}
