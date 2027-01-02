namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Keeps the parts of backups, which are encrypted before they reach it. It should not be on the disk of the sites.
/// Paths use forward slashes.
/// </summary>
public interface ISiteBackupStore
{
    /// <summary>
    /// Looks whether the store can take backups.
    /// </summary>
    /// <param name="hasBackups">Whether it took some before, so a store that is empty now is a wrong one.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Why not, as one of <see cref="SiteBackupErrors"/>, or <see langword="null"/>.</returns>
    Task<string> CheckAsync(bool hasBackups, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes a part. It is there complete or not at all: a write that fails or is cut off leaves nothing that
    /// <see cref="ListAsync"/> or <see cref="OpenReadAsync"/> finds.
    /// </summary>
    /// <param name="path">The path. A part that is there already is replaced.</param>
    /// <param name="write">Writes the content to the stream it is given.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many bytes were written.</returns>
    Task<long> WriteAsync(string path, Func<Stream, CancellationToken, Task> write, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a part.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The content, or <see langword="null"/> when there is none.</returns>
    Task<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the parts below a folder.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Their paths.</returns>
    IAsyncEnumerable<string> ListAsync(string folder, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a part, when it is there.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when it is gone.</returns>
    Task DeleteAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes what writes that were cut off left behind.
    /// </summary>
    /// <param name="folder">The folder to look below.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when they are gone.</returns>
    Task PurgeIncompleteAsync(string folder, CancellationToken cancellationToken = default);
}
