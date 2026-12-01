namespace CrestApps.OrchardCore.ContentTransfer.Models;

public sealed class ContentImportOptions
{
    public const int DefaultImportBatchSize = 100;

    public const int DefaultExportBatchSize = 200;

    /// <summary>
    /// The default maximum size, in bytes, of an uploaded import file. Defaults to 1 GB.
    /// </summary>
    public const long DefaultMaxUploadFileSize = 1_073_741_824;

    /// <summary>
    /// The default chunk size, in bytes, used when uploading import files. Defaults to 25 MB.
    /// This stays below the common pre-application request-body limit (about 28.6 MB /
    /// <c>30000000</c> bytes) enforced by IIS request filtering and several reverse proxies, so the
    /// default upload works out of the box on those hosts without extra configuration.
    /// </summary>
    public const int DefaultMaxUploadChunkSize = 26_214_400;

    public int ImportBatchSize { get; set; } = DefaultImportBatchSize;

    public bool AllowAllContentTypes { get; set; } = true;

    public string[] AllowedContentTypes { get; set; } = [];

    /// <summary>
    /// Whether a row that names an existing item also needs the uploader to hold <c>EditContent</c> on that item (and
    /// <c>PublishContent</c> when the import publishes), checked against the uploader's own principal, so an import
    /// can't change an item its uploader couldn't edit: someone else's item, or one restricted to roles the uploader
    /// isn't in, such as an item Content Access Control restricts. Defaults to <see langword="true"/>. Set it to
    /// <see langword="false"/> to let the import permission of a type update every item of that type, which an import
    /// role that updates items its holders don't own needs.
    /// </summary>
    public bool RequireEditPermissionPerItem { get; set; } = true;

    public int ExportBatchSize { get; set; } = DefaultExportBatchSize;

    /// <summary>
    /// The number of records at which exports are queued for background processing
    /// instead of being downloaded immediately.
    /// </summary>
    public int ExportQueueThreshold { get; set; } = 500;

    /// <summary>
    /// The maximum size, in bytes, of a file that can be uploaded for bulk import. This limit is
    /// independent from the global media library limit so large imports can be allowed without
    /// weakening media upload restrictions. Set to <c>0</c> to disable the size check.
    /// </summary>
    public long MaxUploadFileSize { get; set; } = DefaultMaxUploadFileSize;

    /// <summary>
    /// The maximum chunk size, in bytes, used when uploading import files. When an upload exceeds this
    /// value the file is streamed to the server in chunks so a single request body stays bounded. Set
    /// to <c>0</c> to disable chunked uploads and require the whole file in a single request.
    /// </summary>
    public int MaxUploadChunkSize { get; set; } = DefaultMaxUploadChunkSize;

    /// <summary>
    /// The lifetime of the temporary files created while assembling chunked uploads. Abandoned
    /// uploads older than this value are purged by a background task. Defaults to 1 hour.
    /// </summary>
    public TimeSpan TemporaryFileLifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// The most columns an imported spreadsheet may have. A header cell beyond it fails the file before its rows are
    /// read. Defaults to 1,000.
    /// </summary>
    public int MaxColumns { get; set; } = 1_000;

    /// <summary>
    /// The most data rows an imported spreadsheet may have. Defaults to 1,048,576, Excel's own limit.
    /// </summary>
    public int MaxRows { get; set; } = 1_048_576;

    /// <summary>
    /// The most characters a cell of an imported file (CSV or spreadsheet) may hold, which bounds the memory one cell
    /// takes. Defaults to 1,048,576. It is above Excel's own 32,767 because the module's export writes a long HTML or
    /// Markdown body into one cell, and that file must import again.
    /// </summary>
    public int MaxCellLength { get; set; } = 1_048_576;

    /// <summary>
    /// The most shared strings an imported workbook may hold. They are read into memory when the file opens. Defaults
    /// to 2,000,000.
    /// </summary>
    public int MaxSharedStrings { get; set; } = 2_000_000;
}
