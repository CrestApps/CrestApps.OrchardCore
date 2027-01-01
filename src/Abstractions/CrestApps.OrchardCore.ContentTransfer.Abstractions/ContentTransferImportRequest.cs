namespace CrestApps.OrchardCore.ContentTransfer;

/// <summary>
/// A file to import with <see cref="IContentTransferImporter"/>.
/// </summary>
public sealed class ContentTransferImportRequest
{
    /// <summary>
    /// Gets or sets the id of the import, at most 26 characters. The same id goes on with an import that was stopped.
    /// </summary>
    public string ImportId { get; set; }

    /// <summary>
    /// Gets or sets the content type of the file.
    /// </summary>
    public string ContentType { get; set; }

    /// <summary>
    /// Gets or sets the path of the file in the content transfer file store.
    /// </summary>
    public string StoredFileName { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who imports. What the user may not do, the import does not do.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets whether what is imported is published. It is saved as drafts otherwise.
    /// </summary>
    public bool Publish { get; set; }

    /// <summary>
    /// Gets or sets what the import handlers of the file need to know besides it.
    /// </summary>
    public Action<ContentTransferEntry> Configure { get; set; }
}
