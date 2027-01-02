using CrestApps.OrchardCore.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Takes in the packages of whole Moodle sites: first the manifest, which says what belongs to the package, and then each
/// volume of it, in any order and over any time.
/// </summary>
public interface IMoodlePackageService
{
    /// <summary>
    /// Adds a package by its manifest. A package that was added before is given back, so its upload can go on.
    /// </summary>
    /// <param name="sourceId">The move to add it to, or <see langword="null"/> for the one of the same Moodle site, which is begun when there is none.</param>
    /// <param name="manifest">The manifest.</param>
    /// <param name="userId">The user who adds it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The move and the package, or why it was refused.</returns>
    Task<MoodleSourceResult> AddAsync(string sourceId, Stream manifest, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a package that is in the folder of the server the host's configuration names.
    /// </summary>
    /// <param name="sourceId">The move to add it to, or <see langword="null"/> as for <see cref="AddAsync"/>.</param>
    /// <param name="packageId">The id of the package.</param>
    /// <param name="userId">The user who adds it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The move and the package, or why it was refused.</returns>
    Task<MoodleSourceResult> AddFromServerAsync(string sourceId, string packageId, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores a volume, once it is sure that it is the one the manifest names and that it arrived whole.
    /// </summary>
    /// <param name="sourceId">The move.</param>
    /// <param name="packageId">The package.</param>
    /// <param name="name">The name of the volume.</param>
    /// <param name="content">The volume, which can seek.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The package, or why the volume was refused. A volume that is there already is no error.</returns>
    Task<MoodleSourceResult> AddVolumeAsync(string sourceId, string packageId, string name, Stream content, CancellationToken cancellationToken = default);

    /// <summary>
    /// Keeps the passphrase of an encrypted package, when it is the right one.
    /// </summary>
    /// <param name="sourceId">The move.</param>
    /// <param name="packageId">The package.</param>
    /// <param name="passphrase">The passphrase.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The package, or why it was refused.</returns>
    Task<MoodleSourceResult> SetPassphraseAsync(string sourceId, string packageId, string passphrase, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a package with its files, unless a later one needs them.
    /// </summary>
    /// <param name="sourceId">The move.</param>
    /// <param name="packageId">The package.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The package, or why it stays.</returns>
    Task<MoodleSourceResult> RemoveAsync(string sourceId, string packageId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the manifest of a package.
    /// </summary>
    /// <param name="package">The package.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The manifest, or <see langword="null"/> when it is gone.</returns>
    Task<SitePackageManifest> ReadManifestAsync(MoodleSourcePackage package, CancellationToken cancellationToken = default);
}
