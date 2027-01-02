using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using CrestApps.OrchardCore.Archives;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// What a backup says of itself in <c>moodle_backup.xml</c>: the site it is from, and what is in it.
/// </summary>
internal sealed class MoodleBackupHead
{
    /// <summary>
    /// Gets why the backup can't be read, one of <see cref="MoodleBackupErrors"/>, or <see langword="null"/>.
    /// </summary>
    public string Error { get; private init; }

    /// <summary>
    /// Gets what the error is about.
    /// </summary>
    public string ErrorDetail { get; private init; }

    /// <summary>
    /// Gets the information element.
    /// </summary>
    public XElement Information { get; private init; }

    /// <summary>
    /// Gets the key of the Moodle site.
    /// </summary>
    public string SiteKey { get; private init; }

    /// <summary>
    /// Gets the address of the Moodle site.
    /// </summary>
    public string WwwRoot => MoodleBackupReader.Value(Information, "original_wwwroot");

    /// <summary>
    /// Gets the Moodle release.
    /// </summary>
    public string Release => MoodleBackupReader.Value(Information, "moodle_release");

    /// <summary>
    /// Gets when the backup was made, in UTC.
    /// </summary>
    public DateTime? MadeUtc => MoodleBackupReader.Time(MoodleBackupReader.Value(Information, "backup_date"));

    /// <summary>
    /// Reads the head of an extracted backup.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The head.</returns>
    public static MoodleBackupHead Read(string folder, MoodleBackupLimits limits)
    {
        const string file = "moodle_backup.xml";
        var path = Path.Combine(folder, file);

        if (!File.Exists(path))
        {
            return new MoodleBackupHead { Error = MoodleBackupErrors.NoBackupFile };
        }

        if (MoodleXml.Load(path, limits.MaxXmlCharacters) is not { } root)
        {
            return new MoodleBackupHead { Error = MoodleBackupErrors.InvalidXml, ErrorDetail = file };
        }

        var information = root.Element("information");
        var type = information?.Element("details")?.Elements("detail").Select(detail => MoodleBackupReader.Value(detail, "type")).FirstOrDefault();

        if (information is null || !string.Equals(type, "course", StringComparison.Ordinal))
        {
            return new MoodleBackupHead { Error = MoodleBackupErrors.NotACourse, ErrorDetail = type };
        }

        var site = MoodleBackupReader.Value(information, "original_site_identifier_hash")
            ?? MoodleBackupReader.Value(information, "original_wwwroot")
            ?? "moodle";

        return new MoodleBackupHead
        {
            Information = information,
            SiteKey = GetSiteKey(site),
        };
    }

    /// <summary>
    /// Gets the key of a Moodle. It is the same for a course backup and for a package of the whole site.
    /// </summary>
    /// <param name="site">The hash of its identifier, or its address when a backup doesn't have that.</param>
    /// <returns>The key.</returns>
    public static string GetSiteKey(string site)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(site)))[..12];

    /// <summary>
    /// Gets what the person who made the backup chose for a setting of the whole backup.
    /// </summary>
    /// <param name="name">The name of the setting.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    public string Setting(string name)
        => Information?.Element("settings")?.Elements("setting")
            .Where(setting => MoodleBackupReader.Value(setting, "level") == "root" && MoodleBackupReader.Value(setting, "name") == name)
            .Select(setting => MoodleBackupReader.Value(setting, "value"))
            .FirstOrDefault();

    /// <summary>
    /// Gets a path inside the backup from a directory the backup names.
    /// </summary>
    /// <param name="folder">The folder of the backup.</param>
    /// <param name="directory">The directory the backup names.</param>
    /// <param name="file">The file in it.</param>
    /// <returns>The path from the root of the backup, or <see langword="null"/> when it leaves the backup.</returns>
    public static string Combine(string folder, string directory, string file)
    {
        if (PackagePath.Normalize(directory + "/" + file) is not { } path)
        {
            return null;
        }

        var full = Path.GetFullPath(Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar)));
        var root = folder.EndsWith(Path.DirectorySeparatorChar) ? folder : folder + Path.DirectorySeparatorChar;

        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path : null;
    }
}
