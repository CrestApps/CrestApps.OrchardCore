using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Archives;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.SitePackages;

/// <summary>
/// Extracts the package of a whole Moodle site by the same rules as every other archive somebody uploads.
/// </summary>
public static partial class MoodleSitePackageArchive
{
    /// <summary>
    /// Extracts a package. The caller deletes the folder when it was refused.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="key">The key of an encrypted package.</param>
    /// <param name="open">Opens a volume, or gives <see langword="null"/> when it is not there.</param>
    /// <param name="folder">The empty folder to extract into.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="filesOnly">Whether only the files of Moodle are wanted, and no records or courses.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The error and the part it is about. The error is <see langword="null"/> when everything was extracted.</returns>
    public static (string Error, string Detail) Extract(
        SitePackageManifest manifest,
        SitePackageKey key,
        Func<SitePackageVolume, Stream> open,
        string folder,
        MoodleSitePackageLimits limits,
        bool filesOnly = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(limits);

        try
        {
            using var archive = SitePackageReader.OpenArchive(manifest, key, open);
            var extracted = PackageArchiveExtractor.ExtractTarGz(
                archive,
                folder,
                new PackageArchiveLimits { MaxEntries = limits.MaxEntries, MaxExpandedBytes = limits.MaxExpandedBytes },
                filesOnly ? path => path.StartsWith(SitePackageFormat.FilesFolder + "/", StringComparison.Ordinal) : null,
                cancellationToken);

            if (!extracted.Succeeded)
            {
                return extracted.Error == PackageArchiveErrors.InvalidArchive
                    ? (MoodleBackupErrors.NotAnArchive, null)
                    : (MoodleBackupErrors.UnsafeArchive, $"{extracted.Error}: {extracted.Entry}".TrimEnd(':', ' '));
            }

            // The archive can end before the last volume does. Only a volume that is read to its end is known to be whole.
            archive.CopyTo(Stream.Null);

            return extracted.Files.FirstOrDefault(file => !PartPattern().IsMatch(file)) is { } other
                ? (MoodleBackupErrors.UnsafeArchive, other)
                : default;
        }
        catch (SitePackageException exception)
        {
            return (exception.Error, exception.Detail);
        }
    }

    [GeneratedRegex(@"^(records/[a-z][a-z0-9_]{0,63}\.jsonl|courses/[0-9]{1,19}\.mbz|files/[0-9a-f]{2}/[0-9a-f]{40})\z")]
    private static partial Regex PartPattern();
}
