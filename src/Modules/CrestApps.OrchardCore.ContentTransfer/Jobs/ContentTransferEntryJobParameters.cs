namespace CrestApps.OrchardCore.ContentTransfer.Jobs;

/// <summary>
/// The import or export a run of <see cref="ImportFileJob"/> or <see cref="ExportFileJob"/> processes.
/// </summary>
internal sealed class ContentTransferEntryJobParameters
{
    /// <summary>
    /// Gets or sets the identifier of the entry.
    /// </summary>
    public string EntryId { get; set; }
}
