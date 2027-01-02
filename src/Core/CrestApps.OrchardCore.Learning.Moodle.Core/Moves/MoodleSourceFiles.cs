using CrestApps.OrchardCore.Core.FileStorage;
using Microsoft.AspNetCore.DataProtection;
using OrchardCore.FileStorage;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Keeps the uploaded course backups and packages of the move, encrypted with the keys of the site. They hold everything
/// Moodle knows about its people, so none of them is ever stored as it came.
/// </summary>
public sealed class MoodleSourceFiles
{
    private const string ProtectionPurpose = "CrestApps.OrchardCore.Learning.Moodle.Move.Files.v1";

    private readonly EncryptedFileStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSourceFiles"/> class.
    /// </summary>
    /// <param name="fileStore">The file store of the site.</param>
    /// <param name="dataProtectionProvider">The data protection provider of the site.</param>
    public MoodleSourceFiles(IFileStore fileStore, IDataProtectionProvider dataProtectionProvider)
    {
        _store = new EncryptedFileStore(fileStore, dataProtectionProvider, ProtectionPurpose);
    }

    /// <summary>
    /// Stores a file, and leaves nothing behind when that fails.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="content">The file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that completes when it is stored.</returns>
    public async Task SaveAsync(string key, Stream content, CancellationToken cancellationToken = default)
    {
        try
        {
            await _store.WriteStreamAsync(key, content, cancellationToken);
        }
        catch
        {
            await _store.DeleteAsync(key);

            throw;
        }
    }

    /// <summary>
    /// Opens a file.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or <see langword="null"/> when it isn't there.</returns>
    public Task<Stream> OpenAsync(string key, CancellationToken cancellationToken = default)
        => _store.OpenReadAsync(key, cancellationToken);

    /// <summary>
    /// Deletes a file.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>A task that completes when it is gone.</returns>
    public Task DeleteAsync(string key)
        => _store.DeleteAsync(key);

    /// <summary>
    /// Deletes every file of a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>A task that completes when they are gone.</returns>
    public async Task DeleteAsync(MoodleSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        foreach (var file in source.Files)
        {
            await DeleteAsync(file.StorageKey);
        }

        foreach (var package in source.Packages)
        {
            await DeleteAsync(package);
        }
    }

    /// <summary>
    /// Deletes every file of a package that is the site's own.
    /// </summary>
    /// <param name="package">The package.</param>
    /// <returns>A task that completes when they are gone.</returns>
    public async Task DeleteAsync(MoodleSourcePackage package)
    {
        ArgumentNullException.ThrowIfNull(package);

        foreach (var volume in package.Volumes)
        {
            await DeleteAsync(volume.StorageKey);
        }

        await DeleteAsync(package.ManifestKey);
    }
}
