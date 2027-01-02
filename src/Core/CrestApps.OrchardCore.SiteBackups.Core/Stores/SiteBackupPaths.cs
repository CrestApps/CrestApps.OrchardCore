using System.Globalization;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.SiteBackups.Core.Stores;

/// <summary>
/// Where the parts of backups are in a store.
/// </summary>
internal static partial class SiteBackupPaths
{
    private const string Root = "sites";
    private const string ManifestExtension = ".manifest";
    private const string TimeFormat = "yyyyMMdd'T'HHmmss'Z'";

    /// <summary>
    /// Gets the folder of everything of a site.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <returns>The folder.</returns>
    public static string GetSite(string siteId)
        => $"{Root}/{Check(siteId)}";

    /// <summary>
    /// Gets the folder of the manifests of a site.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <returns>The folder.</returns>
    public static string GetManifests(string siteId)
        => $"{GetSite(siteId)}/backups";

    /// <summary>
    /// Gets the path of a manifest. Its name has the time, so the newest backup is found without opening any.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="backupId">The backup.</param>
    /// <param name="takenUtc">The UTC moment the backup shows.</param>
    /// <returns>The path.</returns>
    public static string GetManifest(string siteId, string backupId, DateTime takenUtc)
        => $"{GetManifests(siteId)}/{takenUtc.ToString(TimeFormat, CultureInfo.InvariantCulture)}-{Check(backupId)}{ManifestExtension}";

    /// <summary>
    /// Gets the folder of the content of a site.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <returns>The folder.</returns>
    public static string GetContents(string siteId)
        => $"{GetSite(siteId)}/content";

    /// <summary>
    /// Gets the path of content.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="blob">The name of the content.</param>
    /// <returns>The path.</returns>
    public static string GetContent(string siteId, string blob)
        => $"{GetContents(siteId)}/{Check(blob)[..2]}/{blob}";

    /// <summary>
    /// Reads the time and the backup from the path of a manifest.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="backupId">The backup.</param>
    /// <param name="takenUtc">The UTC moment the backup shows.</param>
    /// <returns><see langword="true"/> when it is the path of a manifest.</returns>
    public static bool TryReadManifest(string path, out string backupId, out DateTime takenUtc)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        var dash = name.IndexOf('-', StringComparison.Ordinal);
        backupId = null;
        takenUtc = default;

        if (dash < 0 ||
            !name.EndsWith(ManifestExtension, StringComparison.Ordinal) ||
            !DateTime.TryParseExact(name[..dash], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out takenUtc))
        {
            return false;
        }

        backupId = name[(dash + 1)..^ManifestExtension.Length];

        return NameRegex().IsMatch(backupId);
    }

    /// <summary>
    /// Refuses a name that could lead out of its folder.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The name.</returns>
    public static string Check(string name)
        => !string.IsNullOrEmpty(name) && NameRegex().IsMatch(name)
            ? name
            : throw new ArgumentException("It can't be the name of a part of a backup.", nameof(name));

    [GeneratedRegex("^[A-Za-z0-9]{2,128}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex NameRegex();
}
