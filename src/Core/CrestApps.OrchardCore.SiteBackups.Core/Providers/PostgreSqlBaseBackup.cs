using System.Globalization;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.SiteBackups.Core.Providers;

/// <summary>
/// A base backup of a whole PostgreSQL server, as <c>pg_basebackup</c> writes it in the plain format.
/// </summary>
/// <param name="Folder">The folder.</param>
/// <param name="StartedUtc">When it began.</param>
/// <param name="Major">The major version of the server.</param>
internal sealed partial record PostgreSqlBaseBackup(string Folder, DateTime StartedUtc, int Major)
{
    private const string LabelFile = "backup_label";
    private const string VersionFile = "PG_VERSION";

    /// <summary>
    /// Lists the base backups in a folder, newest first. One that is still being written has no label yet.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The base backups.</returns>
    public static IReadOnlyList<PostgreSqlBaseBackup> List(string folder)
        => string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)
            ? []
            : [.. Directory.GetDirectories(folder).Select(Read).Where(backup => backup is not null).OrderByDescending(backup => backup.StartedUtc)];

    private static PostgreSqlBaseBackup Read(string folder)
    {
        var label = Path.Combine(folder, LabelFile);
        var version = Path.Combine(folder, VersionFile);

        // The server writes the time in its own time zone and names it by its letters, which are not unique, so the time of
        // the file is used for any but UTC.
        return File.Exists(label) && File.Exists(version) && int.TryParse(File.ReadAllText(version).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            ? new PostgreSqlBaseBackup(folder, ReadStart(label), major)
            : null;
    }

    private static DateTime ReadStart(string label)
        => StartRegex().Match(File.ReadAllText(label)) is { Success: true } match
            ? DateTime.ParseExact(match.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal)
            : File.GetLastWriteTimeUtc(label);

    [GeneratedRegex(@"^START TIME: (\d{4}-\d\d-\d\d \d\d:\d\d:\d\d) (?:UTC|GMT)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex StartRegex();
}
