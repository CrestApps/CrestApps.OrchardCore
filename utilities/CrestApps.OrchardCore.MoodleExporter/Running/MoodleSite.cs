using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.MoodleExporter.Database;

namespace CrestApps.OrchardCore.MoodleExporter.Running;

/// <summary>
/// What a Moodle says about itself.
/// </summary>
/// <param name="Release">The release, such as <c>4.5.2 (Build: 20250210)</c>.</param>
/// <param name="IdentifierHash">The hash of its identifier, as its course backups have it.</param>
/// <param name="FrontPageId">The id of the course that is its front page.</param>
internal sealed record MoodleSite(string Release, string IdentifierHash, long FrontPageId)
{
    private static readonly Version _oldest = new(3, 9);
    private static readonly Version _oldestTested = new(4, 1);
    private static readonly Version _newestTested = new(5, 3);

    /// <summary>
    /// Gets a remark about the version, or <see langword="null"/> when it is one the exporter is tested with.
    /// </summary>
    public string Remark
        => GetVersion() is { } version && version >= _oldestTested && version <= _newestTested ? null
            : $"The exporter is tested with Moodle {_oldestTested} to {_newestTested}. What this version has and the exporter doesn't know is listed at the end.";

    /// <summary>
    /// Reads it.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The site.</returns>
    public static async Task<MoodleSite> ReadAsync(MoodleDatabase database, CancellationToken cancellationToken)
    {
        if (!database.HasTable("config") || !database.HasTable("course_modules"))
        {
            throw new ExporterException("This database has no Moodle in it, or its tables have another prefix. Say what the names of the tables begin with: --db-prefix mdl_");
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        await foreach (var reader in database.ReadAsync("SELECT name, value FROM {config} WHERE name IN ('release', 'siteidentifier')", cancellationToken))
        {
            values[reader.GetString(0)] = MoodleDatabase.GetText(reader, 1);
        }

        if (string.IsNullOrEmpty(values.GetValueOrDefault("siteidentifier")))
        {
            throw new ExporterException("This Moodle has no identifier. Open any page of it once as an administrator, which gives it one.");
        }

        // Moodle writes the same hash into its course backups, which is how the two are known to be of one site.
#pragma warning disable CA5351
        var hash = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(values["siteidentifier"])));
#pragma warning restore CA5351

        var site = new MoodleSite(
            values.GetValueOrDefault("release") ?? string.Empty,
            hash,
            await database.ReadNumberAsync("SELECT MIN(id) FROM {course} WHERE category = 0", cancellationToken));

        return site.GetVersion() is { } version && version < _oldest
            ? throw new ExporterException($"This is Moodle {site.Release}. The exporter reads Moodle {_oldest} and later. Upgrade a copy of it first.")
            : site;
    }

    private Version GetVersion()
    {
        var number = new string([.. Release.TakeWhile(character => char.IsAsciiDigit(character) || character == '.')]).Trim('.').Split('.');

        return number.Length > 1 && int.TryParse(number[0], CultureInfo.InvariantCulture, out var major) && int.TryParse(number[1], CultureInfo.InvariantCulture, out var minor)
            ? new Version(major, minor)
            : null;
    }
}
