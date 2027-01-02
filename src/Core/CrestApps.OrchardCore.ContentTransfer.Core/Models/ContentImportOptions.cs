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
    /// The most columns an imported file (CSV or spreadsheet) may have. A header with more fails the file before its rows
    /// are read. The <c>Errors</c> columns that downloading the failed rows of a CSV file adds don't count, nor do its empty
    /// columns at the end. Defaults to 1,000.
    /// </summary>
    public int MaxColumns { get; set; } = 1_000;

    /// <summary>
    /// The most data rows an imported spreadsheet may have. Defaults to 1,048,576, Excel's own limit. A CSV file has a limit
    /// of its own, <see cref="MaxCsvRows"/>.
    /// </summary>
    public int MaxRows { get; set; } = 1_048_576;

    /// <summary>
    /// The most data rows an imported CSV file may have. A file with more fails before its first row is imported. Defaults to
    /// <c>0</c>, no limit: a CSV file is read a row at a time, so its size costs time and not memory, and files larger than a
    /// spreadsheet can be are imported as CSV.
    /// </summary>
    public int MaxCsvRows { get; set; }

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

    /// <summary>
    /// The most characters all the shared strings of an imported workbook may hold together. They are all held in
    /// memory while the file is read, so this bounds that memory. Defaults to 50,000,000 (about 100 MB).
    /// </summary>
    public long MaxSharedStringCharacters { get; set; } = 50_000_000;

    /// <summary>
    /// The most cells one row of an imported workbook may have, the header included. A row with more fails the file
    /// before the cells past it are read. Defaults to 16,384, Excel's own column limit.
    /// </summary>
    public int MaxCellsPerRow { get; set; } = 16_384;

    /// <summary>
    /// The most bytes an imported workbook may take once decompressed, all of its parts together. The sizes the archive
    /// declares are checked first, and then the bytes each part really decompresses to, so an archive that understates
    /// its sizes fails too. Defaults to 2 GB.
    /// </summary>
    public long MaxDecompressedSize { get; set; } = 2_147_483_648;

    /// <summary>
    /// The highest ratio of decompressed to compressed size a part of an imported workbook may have. It is checked for
    /// parts of at least 1 MB once decompressed: a real workbook stays well under it and a zip bomb is far above it.
    /// Defaults to 100.
    /// </summary>
    public int MaxCompressionRatio { get; set; } = 100;
}
