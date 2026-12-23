namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Keeps the content of bank files, which holds full account numbers.
/// </summary>
public interface IAchFileContentStore
{
    /// <summary>
    /// Keeps a file.
    /// </summary>
    /// <param name="fileId">The file's id.</param>
    /// <param name="content">The content.</param>
    /// <returns>A task.</returns>
    Task WriteAsync(string fileId, byte[] content);

    /// <summary>
    /// Reads a file.
    /// </summary>
    /// <param name="fileId">The file's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The content, or <see langword="null"/> when there is none or it can't be read.</returns>
    Task<byte[]> ReadAsync(string fileId, CancellationToken cancellationToken = default);
}
