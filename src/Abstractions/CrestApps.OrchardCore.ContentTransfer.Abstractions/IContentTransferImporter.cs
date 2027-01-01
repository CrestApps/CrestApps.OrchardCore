namespace CrestApps.OrchardCore.ContentTransfer;

/// <summary>
/// Imports a stored file the way Bulk Import does, for code that brings several files one after another and waits for each.
/// </summary>
public interface IContentTransferImporter
{
    /// <summary>
    /// Imports a file to its end. An import with the same id that was stopped goes on where it was.
    /// </summary>
    /// <param name="request">What to import.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How it ended. The entry of the import is removed, the file is kept.</returns>
    Task<ContentTransferImportResult> ImportAsync(ContentTransferImportRequest request, CancellationToken cancellationToken = default);
}
