using CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Services;

/// <summary>
/// Takes in the files of national do-not-call registries and keeps the site's copy of each registry.
/// </summary>
public interface IRegistryFileManager
{
    /// <summary>
    /// Stores an uploaded file, to be read in the background.
    /// </summary>
    /// <param name="file">The file's description.</param>
    /// <param name="content">Its content.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The stored file.</returns>
    Task<RegistryFile> AddAsync(RegistryFile file, Stream content, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the files, newest first.
    /// </summary>
    /// <param name="skip">The number of files to leave out.</param>
    /// <param name="take">The most files to return.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The files, and how many there are.</returns>
    Task<(IReadOnlyList<RegistryFile> Files, int Count)> ListAsync(int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the site's copy of a registry.
    /// </summary>
    /// <param name="country">The registry's country.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The copy, or <see langword="null"/> when no file was read yet.</returns>
    Task<RegistryCopy> GetCopyAsync(string country, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the files that wait, oldest download first.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The number of files that were read, whether they could be used or not.</returns>
    Task<int> ProcessAsync(CancellationToken cancellationToken = default);
}
