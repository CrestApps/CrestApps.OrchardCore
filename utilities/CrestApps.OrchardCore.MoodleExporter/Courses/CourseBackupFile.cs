using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Xml;

namespace CrestApps.OrchardCore.MoodleExporter.Courses;

/// <summary>
/// Reads what a course backup (<c>.mbz</c>) says about itself, without extracting it.
/// </summary>
internal static class CourseBackupFile
{
    private const string Description = "moodle_backup.xml";

    /// <summary>
    /// Reads a file.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What it says, or <see langword="null"/> when it isn't a course backup.</returns>
    public static async Task<CourseBackupInfo> ReadAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var isZip = file.ReadByte() == 'P' && file.ReadByte() == 'K';
            file.Position = 0;

            if (isZip)
            {
                await using var zip = new ZipArchive(file, ZipArchiveMode.Read);

                if (zip.GetEntry(Description) is not { } entry)
                {
                    return null;
                }

                await using var content = await entry.OpenAsync(cancellationToken);

                return Read(content);
            }

            await using var gzip = new GZipStream(file, CompressionMode.Decompress);
            await using var tar = new TarReader(gzip);

            while (await tar.GetNextEntryAsync(copyData: false, cancellationToken) is { } entry)
            {
                if (entry.Name.TrimStart('.', '/') == Description && entry.DataStream is not null)
                {
                    return Read(entry.DataStream);
                }
            }

            return null;
        }
        catch (Exception exception) when (exception is InvalidDataException or XmlException or EndOfStreamException or FormatException)
        {
            return null;
        }
    }

    private static CourseBackupInfo Read(Stream stream)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        string course = null;
        string site = null;
        var made = 0L;

        reader.MoveToContent();

        while (!reader.EOF && (course is null || site is null || made == 0))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();

                continue;
            }

            switch (reader.Name)
            {
                case "original_course_id":
                    course = reader.ReadElementContentAsString();
                    break;
                case "original_site_identifier_hash":
                    site = reader.ReadElementContentAsString();
                    break;
                case "backup_date":
                    made = long.Parse(reader.ReadElementContentAsString(), NumberStyles.None, CultureInfo.InvariantCulture);
                    break;
                default:
                    reader.Read();
                    break;
            }
        }

        return course is null || site is null ? null : new CourseBackupInfo(course, site, DateTimeOffset.FromUnixTimeSeconds(made).UtcDateTime);
    }
}
