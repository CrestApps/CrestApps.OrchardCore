using CrestApps.OrchardCore.Archives;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Extracts a course backup (<c>.mbz</c>), which is a zip archive or a gzip-compressed tar archive, by the safe archive
/// rules of learning packages.
/// </summary>
internal static class MoodleBackupArchive
{
    private enum ArchiveKind
    {
        None,
        Zip,
        TarGz,
    }

    /// <summary>
    /// Extracts a backup into an empty folder.
    /// </summary>
    /// <param name="archive">The backup, readable and seekable.</param>
    /// <param name="folder">The empty folder.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why the backup was refused, or <see langword="null"/>.</returns>
    public static MoodleBackupReadResult Extract(Stream archive, string folder, MoodleBackupLimits limits, CancellationToken cancellationToken)
    {
        var archiveLimits = new PackageArchiveLimits
        {
            MaxEntries = limits.MaxEntries,
            MaxExpandedBytes = limits.MaxExpandedBytes,
        };

        var extracted = Detect(archive) switch
        {
            ArchiveKind.Zip => PackageArchiveExtractor.Extract(archive, folder, archiveLimits, cancellationToken),
            ArchiveKind.TarGz => PackageArchiveExtractor.ExtractTarGz(archive, folder, archiveLimits, cancellationToken),
            _ => null,
        };

        if (extracted is null || (!extracted.Succeeded && extracted.Error == PackageArchiveErrors.InvalidArchive))
        {
            return new MoodleBackupReadResult { Error = MoodleBackupErrors.NotAnArchive };
        }

        return extracted.Succeeded
            ? null
            : new MoodleBackupReadResult
            {
                Error = MoodleBackupErrors.UnsafeArchive,
                ErrorDetail = string.IsNullOrEmpty(extracted.Entry) ? extracted.Error : extracted.Error + ": " + extracted.Entry,
            };
    }

    private static ArchiveKind Detect(Stream archive)
    {
        if (!archive.CanSeek)
        {
            return ArchiveKind.None;
        }

        var start = archive.Position;
        Span<byte> head = stackalloc byte[4];
        var read = 0;

        while (read < head.Length)
        {
            var count = archive.Read(head[read..]);

            if (count == 0)
            {
                break;
            }

            read += count;
        }

        archive.Position = start;

        if (read >= 2 && head[0] == 0x1F && head[1] == 0x8B)
        {
            return ArchiveKind.TarGz;
        }

        return read == 4 && head[0] == (byte)'P' && head[1] == (byte)'K' && head[2] is 3 or 5 && head[3] is 4 or 6
            ? ArchiveKind.Zip
            : ArchiveKind.None;
    }
}
