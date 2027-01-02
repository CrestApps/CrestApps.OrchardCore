using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// Reads packages. A package is a file somebody uploads, so nothing in it is believed before it is checked.
/// </summary>
public static partial class SitePackageReader
{
    /// <summary>
    /// Reads a manifest.
    /// </summary>
    /// <param name="stream">The file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The manifest, or why it can't be used.</returns>
    public static async Task<SitePackageManifestResult> ReadManifestAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (await ReadLimitedAsync(stream, cancellationToken) is not { } json)
        {
            return new SitePackageManifestResult { Error = SitePackageErrors.NotAManifest };
        }

        try
        {
            // The version comes first: a newer manifest may look different everywhere else.
            using (var document = JsonDocument.Parse(json))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object
                    || !document.RootElement.TryGetProperty("format", out var format)
                    || format.ValueKind != JsonValueKind.String
                    || format.GetString() != SitePackageFormat.Name
                    || !document.RootElement.TryGetProperty("version", out var version)
                    || !version.TryGetInt32(out var number))
                {
                    return new SitePackageManifestResult { Error = SitePackageErrors.NotAManifest };
                }

                if (number > SitePackageFormat.Version)
                {
                    return new SitePackageManifestResult { Error = SitePackageErrors.NewerVersion, ErrorDetail = $"{number}" };
                }
            }

            var manifest = JsonSerializer.Deserialize(json, SitePackageJson.Default.SitePackageManifest);

            return IsUsable(manifest)
                ? new SitePackageManifestResult { Manifest = manifest }
                : new SitePackageManifestResult { Error = SitePackageErrors.NotAManifest };
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return new SitePackageManifestResult { Error = SitePackageErrors.NotAManifest };
        }
    }

    /// <summary>
    /// Checks a file that is said to be a volume of a package.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="name">The name of the file.</param>
    /// <param name="stream">The file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The error and what it is about; the error is <see langword="null"/> for a volume that is whole.</returns>
    public static async Task<(string Error, string Detail)> CheckVolumeAsync(SitePackageManifest manifest, string name, Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(stream);

        if (manifest.Volumes.FirstOrDefault(volume => volume.Name == name) is not { } volume)
        {
            return (SitePackageErrors.VolumeUnknown, name);
        }

        var (size, hash) = await HashAsync(stream, cancellationToken);

        if (hash == volume.Sha256)
        {
            return default;
        }

        return manifest.Volumes.FirstOrDefault(other => other.Sha256 == hash) is { } other ? (SitePackageErrors.VolumeMisplaced, other.Name)
            : size < volume.Size ? (SitePackageErrors.VolumeTruncated, name)
            : size > volume.Size ? (SitePackageErrors.VolumeTooLarge, name)
            : (SitePackageErrors.VolumeAltered, name);
    }

    /// <summary>
    /// Opens the archive in the volumes, a gzip-compressed tar archive. Reading it throws a
    /// <see cref="SitePackageException"/> when a volume is missing or isn't what was written.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="key">The key of an encrypted package.</param>
    /// <param name="open">Opens a volume, or gives <see langword="null"/> when it is not there.</param>
    /// <returns>The archive.</returns>
    public static Stream OpenArchive(SitePackageManifest manifest, SitePackageKey key, Func<SitePackageVolume, Stream> open)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(open);

        if ((manifest.Encryption is null) != (key is null))
        {
            throw new SitePackageException(SitePackageErrors.PassphraseMissing, manifest.PackageId);
        }

        return new SitePackageVolumeReader(manifest, key, open);
    }

    private static bool IsUsable(SitePackageManifest manifest)
        => manifest is { Site.IdentifierHash.Length: > 0, Tables: not null, Courses: not null, Files: not null, MissingTables: not null, BasedOn: not null }
            && IdPattern().IsMatch(manifest.PackageId ?? string.Empty)
            && manifest.BasedOn.All(id => IdPattern().IsMatch(id ?? string.Empty))
            && manifest.Tables.All(table => TablePattern().IsMatch(table.Key) && table.Value is { Rows: >= 0 })
            && manifest.Courses.All(course => course is not null && NumberPattern().IsMatch(course.Id ?? string.Empty))
            && (manifest.Encryption is null || SitePackageKey.IsValid(manifest.Encryption))
            && manifest.Volumes is { Count: > 0 }
            && manifest.Volumes.Index().All(volume => volume.Item is { Size: > 0 and <= SitePackageFormat.MaximumVolumeSize }
                && volume.Item.Name == SitePackageVolumeWriter.GetName(manifest.PackageId, volume.Index + 1)
                && HashPattern().IsMatch(volume.Item.Sha256 ?? string.Empty));

    private static async Task<byte[]> ReadLimitedAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream();
        var buffer = new byte[81920];
        int read;

        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (content.Length + read > SitePackageFormat.MaximumManifestSize)
            {
                return null;
            }

            content.Write(buffer, 0, read);
        }

        return content.ToArray();
    }

    private static async Task<(long Size, string Hash)> HashAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        var size = 0L;

        try
        {
            int read;

            while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                size += read;

                if (size > SitePackageFormat.MaximumVolumeSize)
                {
                    break;
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return (size, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{7,99}\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,63}\z")]
    private static partial Regex TablePattern();

    [GeneratedRegex(@"^[0-9]{1,19}\z")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"^[0-9a-f]{64}\z")]
    private static partial Regex HashPattern();
}
