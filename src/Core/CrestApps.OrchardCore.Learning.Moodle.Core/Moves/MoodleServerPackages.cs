using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Finds the packages an operator put in the folder of the server that the host's configuration names. A site sees only
/// the folder with its own name.
/// </summary>
public sealed class MoodleServerPackages
{
    private const int MaximumPackages = 100;

    private readonly string _folder;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleServerPackages"/> class.
    /// </summary>
    /// <param name="options">The options of the move.</param>
    /// <param name="shellSettings">The settings of the site.</param>
    /// <param name="logger">The logger.</param>
    public MoodleServerPackages(IOptions<MoodleMoveOptions> options, ShellSettings shellSettings, ILogger<MoodleServerPackages> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(shellSettings);

        _folder = string.IsNullOrWhiteSpace(options.Value.PackageFolder) ? null : Path.Combine(options.Value.PackageFolder, shellSettings.Name);
        _logger = logger;
    }

    /// <summary>
    /// Lists the packages in the folder.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The manifests, the newest first; none when the host names no folder.</returns>
    public async Task<IReadOnlyList<SitePackageManifest>> ListAsync(CancellationToken cancellationToken = default)
    {
        if (_folder is null || !Directory.Exists(_folder))
        {
            return [];
        }

        var manifests = new List<SitePackageManifest>();

        foreach (var path in Directory.EnumerateFiles(_folder, "*" + SitePackageFormat.ManifestExtension).Take(MaximumPackages))
        {
            try
            {
                await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

                if ((await SitePackageReader.ReadManifestAsync(stream, cancellationToken)).Manifest is { } manifest)
                {
                    manifests.Add(manifest);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(exception, "The manifest '{Path}' of a Moodle package could not be read.", path);
            }
        }

        return [.. manifests.DistinctBy(manifest => manifest.PackageId).OrderByDescending(manifest => manifest.SnapshotUtc)];
    }

    /// <summary>
    /// Finds the first volume of a package that isn't in the folder in its full size.
    /// </summary>
    /// <param name="manifest">The manifest of the package.</param>
    /// <returns>The name of the volume, or <see langword="null"/> when all are there.</returns>
    public string FindMissingVolume(SitePackageManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        return manifest.Volumes.FirstOrDefault(volume => _folder is null || new FileInfo(Path.Combine(_folder, volume.Name)) is not { Exists: true } file || file.Length != volume.Size)?.Name;
    }

    /// <summary>
    /// Opens a volume.
    /// </summary>
    /// <param name="name">Its name, as a manifest that was read here gives it.</param>
    /// <returns>The volume, or <see langword="null"/> when it isn't there any more.</returns>
    public Stream Open(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        var path = _folder is null ? null : Path.Combine(_folder, Path.GetFileName(name));

        return path is not null && File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
    }
}
