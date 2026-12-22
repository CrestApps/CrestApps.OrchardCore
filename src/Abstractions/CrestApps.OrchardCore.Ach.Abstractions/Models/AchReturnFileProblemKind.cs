namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// What can be wrong with a bank's return file.
/// </summary>
public enum AchReturnFileProblemKind
{
    /// <summary>
    /// An addenda record too short to read.
    /// </summary>
    ShortAddenda,

    /// <summary>
    /// A batch without its control record.
    /// </summary>
    MissingBatchControl,

    /// <summary>
    /// A batch control record of a batch that was not opened.
    /// </summary>
    UnopenedBatch,

    /// <summary>
    /// A batch control that counts other entry and addenda records than its batch holds.
    /// </summary>
    BatchRecordCount,

    /// <summary>
    /// A file without its control record.
    /// </summary>
    MissingFileControl,

    /// <summary>
    /// A file control that counts other batches than the file holds.
    /// </summary>
    FileBatchCount,

    /// <summary>
    /// A file control that counts other entry and addenda records than the file holds.
    /// </summary>
    FileRecordCount,
}
