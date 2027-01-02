using System.Formats.Tar;
using System.IO.Compression;
using System.Text.Json;

namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// Writes a package: its parts as one compressed archive cut into volumes, and the manifest at the end.
/// </summary>
public static class SitePackageWriter
{
    /// <summary>
    /// Writes the volumes. The same parts give the same bytes before they are encrypted, so a try that was stopped goes on
    /// after the last volume it completed.
    /// </summary>
    /// <param name="manifest">The manifest, which gets the volumes.</param>
    /// <param name="parts">The parts, always in the same order.</param>
    /// <param name="folder">The folder to write to.</param>
    /// <param name="volumeSize">The largest size of a volume.</param>
    /// <param name="key">The key, or <see langword="null"/> for a package that isn't encrypted.</param>
    /// <param name="completed">Is told of each volume that is complete.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public static async Task WriteVolumesAsync(
        SitePackageManifest manifest,
        IEnumerable<SitePackagePart> parts,
        string folder,
        long volumeSize,
        SitePackageKey key = null,
        Action<SitePackageVolume> completed = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentOutOfRangeException.ThrowIfLessThan(volumeSize, SitePackageFormat.MinimumVolumeSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(volumeSize, SitePackageFormat.MaximumVolumeSize);

        await using var volumes = new SitePackageVolumeWriter(folder, manifest.PackageId, volumeSize, key, [.. manifest.Volumes], completed);

        await using (var gzip = new GZipStream(volumes, CompressionLevel.Fastest, leaveOpen: true))
        await using (var tar = new TarWriter(gzip, TarEntryFormat.Gnu, leaveOpen: true))
        {
            foreach (var part in parts)
            {
                await using var content = new FileStream(part.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan | FileOptions.Asynchronous);

                if (content.Length != part.Size)
                {
                    throw new IOException($"The file {part.Path} has changed since it was listed.");
                }

                // No time and no owner: they would make each try differ.
                await tar.WriteEntryAsync(new GnuTarEntry(TarEntryType.RegularFile, part.Name) { DataStream = content, ModificationTime = DateTimeOffset.UnixEpoch }, cancellationToken);
            }
        }

        volumes.Complete();
        manifest.Encryption = key?.Encryption;
        manifest.Volumes = [.. volumes.Volumes];
    }

    /// <summary>
    /// Writes the manifest, which makes the package complete.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="folder">The folder of the volumes.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The path of the manifest.</returns>
    public static async Task<string> WriteManifestAsync(SitePackageManifest manifest, string folder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrEmpty(folder);

        manifest.Format = SitePackageFormat.Name;
        manifest.Version = SitePackageFormat.Version;

        var path = Path.Combine(folder, manifest.PackageId + SitePackageFormat.ManifestExtension);
        await File.WriteAllBytesAsync(path + SitePackageVolumeWriter.PartialExtension, JsonSerializer.SerializeToUtf8Bytes(manifest, SitePackageJson.Readable.SitePackageManifest), cancellationToken);
        File.Move(path + SitePackageVolumeWriter.PartialExtension, path, overwrite: true);

        return path;
    }
}
