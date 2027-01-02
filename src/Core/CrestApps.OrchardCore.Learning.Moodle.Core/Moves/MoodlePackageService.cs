using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The default <see cref="IMoodlePackageService"/>.
/// </summary>
public sealed class MoodlePackageService : IMoodlePackageService
{
    private readonly IMoodleSourceStore _sources;
    private readonly IMoodleSourceService _service;
    private readonly MoodleSourceGuard _guard;
    private readonly MoodleSourceWorkspaces _workspaces;
    private readonly MoodleSourceFiles _files;
    private readonly MoodleServerPackages _serverPackages;
    private readonly MoodlePackagePreparer _preparer;
    private readonly IClock _clock;
    private readonly MoodleMoveOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePackageService"/> class.
    /// </summary>
    /// <param name="sources">The moves.</param>
    /// <param name="service">Begins and deletes a move.</param>
    /// <param name="guard">Lets one change at a time be made.</param>
    /// <param name="workspaces">The extracted packages.</param>
    /// <param name="files">The stored packages.</param>
    /// <param name="serverPackages">The packages in the folder of the server.</param>
    /// <param name="preparer">Protects the passphrases.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The options of the move.</param>
    public MoodlePackageService(
        IMoodleSourceStore sources,
        IMoodleSourceService service,
        MoodleSourceGuard guard,
        MoodleSourceWorkspaces workspaces,
        MoodleSourceFiles files,
        MoodleServerPackages serverPackages,
        MoodlePackagePreparer preparer,
        IClock clock,
        IOptions<MoodleMoveOptions> options)
    {
        _sources = sources;
        _service = service;
        _guard = guard;
        _workspaces = workspaces;
        _files = files;
        _serverPackages = serverPackages;
        _preparer = preparer;
        _clock = clock;
        _options = options.Value;
    }

    /// <inheritdoc/>
    public async Task<MoodleSourceResult> AddAsync(string sourceId, Stream manifest, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        var read = await SitePackageReader.ReadManifestAsync(manifest, cancellationToken);

        return read.Manifest is null
            ? new MoodleSourceResult { Error = read.Error, ErrorDetail = read.ErrorDetail }
            : await AddAsync(sourceId, read.Manifest, isOnServer: false, userId, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<MoodleSourceResult> AddFromServerAsync(string sourceId, string packageId, string userId, CancellationToken cancellationToken = default)
    {
        if ((await _serverPackages.ListAsync(cancellationToken)).FirstOrDefault(manifest => manifest.PackageId == packageId) is not { } manifest)
        {
            return new MoodleSourceResult { Error = MoodleSourceErrors.NotFound };
        }

        // The hashes are checked when the package is extracted, as reading it all here could take an hour.
        return _serverPackages.FindMissingVolume(manifest) is { } missing
            ? new MoodleSourceResult { Error = SitePackageErrors.VolumeMissing, ErrorDetail = missing }
            : await AddAsync(sourceId, manifest, isOnServer: true, userId, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<MoodleSourceResult> AddVolumeAsync(string sourceId, string packageId, string name, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (await FindAsync(sourceId, packageId, cancellationToken) is not { } package || await ReadManifestAsync(package, cancellationToken) is not { } manifest)
        {
            return new MoodleSourceResult { Error = MoodleSourceErrors.NotFound };
        }

        var (error, detail) = await SitePackageReader.CheckVolumeAsync(manifest, name, content, cancellationToken);

        if (error is not null)
        {
            return new MoodleSourceResult { Error = error, ErrorDetail = detail };
        }

        // Somebody else may be uploading the same volume. Each stores a file of their own, and the first one counts.
        var key = $"{sourceId}/{packageId}/{name}/{UniqueId.GenerateId()}";
        content.Position = 0;
        await _files.SaveAsync(key, content, cancellationToken);

        var isUsed = false;
        var result = await _guard.ChangeAsync(
            sourceId,
            async source =>
            {
                if (source.Packages.FirstOrDefault(package => package.Id == packageId) is not { } package || package.Volumes.FirstOrDefault(volume => volume.Name == name) is not { } volume)
                {
                    return new MoodleSourceResult { Error = MoodleSourceErrors.NotFound };
                }

                if (volume.StorageKey is null && !package.IsOnServer)
                {
                    volume.StorageKey = key;
                    await _guard.SaveAsync(source, CancellationToken.None);
                    isUsed = true;
                }

                return new MoodleSourceResult { Source = source, Package = package };
            },
            cancellationToken);

        if (!isUsed)
        {
            await _files.DeleteAsync(key);
        }

        return await PreparedAsync(result);
    }

    /// <inheritdoc/>
    public async Task<MoodleSourceResult> SetPassphraseAsync(string sourceId, string packageId, string passphrase, CancellationToken cancellationToken = default)
    {
        if (await FindAsync(sourceId, packageId, cancellationToken) is not { } found || await ReadManifestAsync(found, cancellationToken) is not { } manifest)
        {
            return new MoodleSourceResult { Error = MoodleSourceErrors.NotFound };
        }

        if (manifest.Encryption is null)
        {
            return new MoodleSourceResult { Package = found };
        }

        if (string.IsNullOrEmpty(passphrase) || SitePackageKey.Open(manifest.Encryption, passphrase) is null)
        {
            return new MoodleSourceResult { Error = SitePackageErrors.PassphraseWrong };
        }

        return await PreparedAsync(await _guard.ChangeAsync(
            sourceId,
            async source =>
            {
                if (source.Packages.FirstOrDefault(package => package.Id == packageId) is not { } package)
                {
                    return new MoodleSourceResult { Error = MoodleSourceErrors.NotFound };
                }

                package.ProtectedPassphrase = _preparer.Protect(passphrase);
                await _guard.SaveAsync(source, CancellationToken.None);

                return new MoodleSourceResult { Source = source, Package = package };
            },
            cancellationToken));
    }

    /// <inheritdoc/>
    public Task<MoodleSourceResult> RemoveAsync(string sourceId, string packageId, CancellationToken cancellationToken = default)
        => _guard.ChangeAsync(
            sourceId,
            async source =>
            {
                if (source.Packages.FirstOrDefault(package => package.Id == packageId) is not { } package)
                {
                    return new MoodleSourceResult { Error = MoodleSourceErrors.NotFound };
                }

                if (source.Packages.Any(other => other.BasedOn.Contains(packageId)))
                {
                    return new MoodleSourceResult { Error = MoodleSourceErrors.PackageNeeded };
                }

                source.Packages.Remove(package);

                if (!source.Packages.Any(other => other.HasPasswords))
                {
                    source.ProtectedPeppers.Clear();
                }

                await _guard.SaveAsync(source, cancellationToken);
                await _files.DeleteAsync(package);
                _workspaces.Remove(sourceId);

                return new MoodleSourceResult { Source = source, Package = package };
            },
            cancellationToken);

    /// <inheritdoc/>
    public async Task<SitePackageManifest> ReadManifestAsync(MoodleSourcePackage package, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);

        await using var stored = await _files.OpenAsync(package.ManifestKey, cancellationToken);

        return stored is null ? null : (await SitePackageReader.ReadManifestAsync(stored, cancellationToken)).Manifest;
    }

    private async Task<MoodleSourcePackage> FindAsync(string sourceId, string packageId, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(sourceId) ? null : (await _sources.FindByIdAsync(sourceId, cancellationToken))?.Packages.FirstOrDefault(package => package.Id == packageId);

    private async Task<MoodleSourceResult> AddAsync(string sourceId, SitePackageManifest manifest, bool isOnServer, string userId, CancellationToken cancellationToken)
    {
        // The packages of a site belong together, as a later one has only the files that are new.
        sourceId = string.IsNullOrEmpty(sourceId)
            ? (await _sources.FindForPackagesAsync(MoodleSourcePackage.GetSiteKey(manifest), cancellationToken))?.ItemId
            : sourceId;

        var isNew = sourceId is null;
        sourceId ??= (await _service.CreateAsync(null, userId, cancellationToken)).ItemId;
        var result = await _guard.ChangeAsync(sourceId, source => AddAsync(source, manifest, isOnServer), cancellationToken);

        if (!result.Succeeded && isNew)
        {
            // A move begins with a package that can be read, so a refused one leaves nothing behind.
            await _service.DeleteAsync(sourceId, CancellationToken.None);
        }

        return await PreparedAsync(result);
    }

    private async Task<MoodleSourceResult> AddAsync(MoodleSource source, SitePackageManifest manifest, bool isOnServer)
    {
        if (source.Files.Count > 0)
        {
            return new MoodleSourceResult { Error = MoodleSourceErrors.HasBackups };
        }

        var siteKey = MoodleSourcePackage.GetSiteKey(manifest);

        if (source.SiteKey is not null && source.SiteKey != siteKey)
        {
            return new MoodleSourceResult { Error = MoodleBackupErrors.SeveralSites, ErrorDetail = manifest.Site.WwwRoot };
        }

        var package = MoodleSourcePackage.From(manifest);

        if (source.Packages.FirstOrDefault(other => other.Id == package.Id) is { } same)
        {
            return same.Volumes.Select(volume => volume.Hash).SequenceEqual(package.Volumes.Select(volume => volume.Hash), StringComparer.Ordinal)
                ? new MoodleSourceResult { Source = source, Package = same }
                : new MoodleSourceResult { Error = MoodleSourceErrors.AlreadyAdded, ErrorDetail = same.Id };
        }

        if (package.BasedOn.FirstOrDefault(id => source.Packages.All(other => other.Id != id)) is { } missing)
        {
            return new MoodleSourceResult { Error = SitePackageErrors.EarlierPackageMissing, ErrorDetail = missing };
        }

        if (source.Packages.Count >= _options.MaximumPackages)
        {
            return new MoodleSourceResult { Error = MoodleSourceErrors.TooManyFiles, ErrorDetail = _options.MaximumPackages.ToString(CultureInfo.InvariantCulture) };
        }

        package.AddedUtc = _clock.UtcNow;
        package.IsOnServer = isOnServer;
        package.ManifestKey = $"{source.ItemId}/{package.Id}/manifest";

        using (var content = new MemoryStream(manifest.ToJson()))
        {
            await _files.SaveAsync(package.ManifestKey, content);
        }

        source.SiteKey = siteKey;
        source.WwwRoot = manifest.Site.WwwRoot;
        source.Release = manifest.Site.Release;
        source.Title = string.IsNullOrEmpty(source.Title) ? manifest.Site.WwwRoot : source.Title;
        source.Packages.Add(package);
        source.FilesDeletedUtc = null;

        await _guard.SaveAsync(source, CancellationToken.None);

        return new MoodleSourceResult { Source = source, Package = package };
    }

    // A package that can be read is extracted at once, so that it is ready when somebody asks for it.
    private async Task<MoodleSourceResult> PreparedAsync(MoodleSourceResult result)
    {
        if (result.Package?.IsUsable() == true)
        {
            await _workspaces.PrepareAsync(result.Source, CancellationToken.None);
        }

        return result;
    }
}
