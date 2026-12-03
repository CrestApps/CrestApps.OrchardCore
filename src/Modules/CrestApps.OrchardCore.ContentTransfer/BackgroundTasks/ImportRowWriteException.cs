namespace CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;

/// <summary>
/// Saving a row failed after the row began to change its item. The batch's session already holds what the row
/// changed, so the batch is rolled back and the row is skipped, with this error, when the batch runs again.
/// </summary>
internal sealed class ImportRowWriteException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImportRowWriteException"/> class.
    /// </summary>
    /// <param name="rowIndex">The row whose save failed.</param>
    /// <param name="innerException">Why the save failed.</param>
    public ImportRowWriteException(int rowIndex, Exception innerException)
        : base(innerException?.Message, innerException)
    {
        RowIndex = rowIndex;
    }

    /// <summary>
    /// Gets the row whose save failed.
    /// </summary>
    public int RowIndex { get; }
}
