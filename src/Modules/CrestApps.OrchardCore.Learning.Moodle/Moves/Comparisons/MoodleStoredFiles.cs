using System.IO.Compression;
using System.Security.Cryptography;
using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Packages.Core.Services;
using CrestApps.OrchardCore.Learning.Packages.Models;
using OrchardCore.ContentManagement;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Reads the files an item has here, by the hash Moodle gives its own: the SHA-1 of what is in them.
/// </summary>
internal sealed class MoodleStoredFiles
{
    private readonly IMediaFileStore _media;
    private readonly IProtectedFileStore<LearningPackageFiles> _packages;

    public MoodleStoredFiles(
        IMediaFileStore media,
        IProtectedFileStore<LearningPackageFiles> packages)
    {
        _media = media;
        _packages = packages;
    }

    /// <summary>
    /// Hashes the files of an item in the media library. One of another length than those that are looked for can't be
    /// any of them and is not read.
    /// </summary>
    public async Task<HashSet<string>> HashMediaAsync(ContentItem item, IReadOnlySet<long> lengths, CancellationToken cancellationToken)
    {
        var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folder = $"mediafields/{item.ContentType}/{item.ContentItemId}";

        if (await _media.GetDirectoryInfoAsync(folder) is null)
        {
            return hashes;
        }

        await foreach (var entry in _media.GetDirectoryContentAsync(folder, includeSubDirectories: true).WithCancellation(cancellationToken))
        {
            if (entry.IsDirectory || !lengths.Contains(entry.Length))
            {
                continue;
            }

            await using var content = await _media.GetFileStreamAsync(entry.Path);
            hashes.Add(await HashAsync(content, cancellationToken));
        }

        return hashes;
    }

    /// <summary>
    /// Hashes what is in the package of an item. The package itself is packed anew when it is imported.
    /// </summary>
    public async Task<HashSet<string>> HashPackageAsync(ContentItem item, CancellationToken cancellationToken)
    {
        if (!item.TryGet<LearningPackagePart>(out var part)
            || string.IsNullOrEmpty(part.PackageFileId)
            || await _packages.OpenAsync(part.PackageFileId, cancellationToken) is not { } package)
        {
            return [];
        }

        await using (package)
        {
            return await HashArchiveAsync(package, cancellationToken);
        }
    }

    /// <summary>
    /// Hashes what is in a zip archive.
    /// </summary>
    public static async Task<HashSet<string>> HashArchiveAsync(Stream content, CancellationToken cancellationToken)
    {
        var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        await using var archive = await ZipArchive.CreateAsync(content, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: null, cancellationToken);

        foreach (var entry in archive.Entries.Where(entry => entry.Length > 0))
        {
            await using var file = await entry.OpenAsync(cancellationToken);
            hashes.Add(await HashAsync(file, cancellationToken));
        }

        return hashes;
    }

    // Moodle names its files by this hash, so nothing else can be compared with it. It protects nothing here.
#pragma warning disable CA5350
    private static async Task<string> HashAsync(Stream content, CancellationToken cancellationToken)
        => Convert.ToHexStringLower(await SHA1.HashDataAsync(content, cancellationToken));
#pragma warning restore CA5350
}
