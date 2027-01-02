namespace CrestApps.OrchardCore.ContentTransfer;

/// <summary>
/// How an import with <see cref="IContentTransferImporter"/> ended.
/// </summary>
/// <param name="Status">The status. An import somebody paused, or that another server does, is not completed.</param>
/// <param name="Error">Why it failed, or <see langword="null"/>.</param>
/// <param name="FailedRows">The message of each row that was not imported or needs attention, by the number of the row, counted from 1.</param>
public sealed record ContentTransferImportResult(
    ContentTransferEntryStatus Status,
    string Error,
    IReadOnlyDictionary<int, string> FailedRows)
{
    /// <summary>
    /// Gets whether the file was read to its end.
    /// </summary>
    public bool IsCompleted
        => Status is ContentTransferEntryStatus.Completed or ContentTransferEntryStatus.CompletedWithErrors;
}
