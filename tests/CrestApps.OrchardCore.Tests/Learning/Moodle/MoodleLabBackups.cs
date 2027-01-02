using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using CrestApps.OrchardCore.Learning.Moodle.Core;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

/// <summary>
/// The course backups the real Moodle sites of the test lab made (see <c>tests/moodle-lab</c>).
/// </summary>
internal static class MoodleLabBackups
{
    /// <summary>
    /// The Moodle versions the lab runs.
    /// </summary>
    public static TheoryData<string> Versions { get; } = new("4.1", "4.5", "5.3");

    /// <summary>
    /// The file with what the lab put into Moodle.
    /// </summary>
    public static string ExpectedPath { get; } = Path.Combine(AppContext.BaseDirectory, "moodle-lab", "expected.json");

    /// <summary>
    /// Gets the script that checks a report against the backups, and knows nothing of the product.
    /// </summary>
    public static string ReportCheckPath { get; } = Path.Combine(AppContext.BaseDirectory, "moodle-lab", "check_report.py");

    /// <summary>
    /// Gets the backups of a version.
    /// </summary>
    /// <param name="version">The Moodle version, such as 4.5.</param>
    /// <returns>The short names of their courses.</returns>
    public static string[] CoursesOf(string version)
        => [.. Directory.GetFiles(Path.GetDirectoryName(PathOf(version, "any")), "*.mbz").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal)];

    /// <summary>
    /// The path of a backup.
    /// </summary>
    public static string PathOf(string version, string course)
        => Path.Combine(AppContext.BaseDirectory, "moodle-lab", version, course + ".mbz");

    /// <summary>
    /// Reads a backup the way the import does.
    /// </summary>
    public static async Task<MoodleBackup> ReadAsync(string version, string course)
    {
        using var folder = new TempFolder();
        await using var file = File.OpenRead(PathOf(version, course));

        var result = await MoodleBackupReader.ExtractAndReadAsync(file, folder.Path, new MoodleBackupLimits(), TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, result.Error + " " + result.ErrorDetail);

        return result.Backup;
    }

    /// <summary>
    /// Copies a backup with one of its files changed, for what the lab doesn't have.
    /// </summary>
    public static async Task<Stream> ChangeAsync(string version, string course, string fileName, Func<string, string> change)
    {
        var copy = new MemoryStream();
        var hasChanged = false;

        await using (var file = File.OpenRead(PathOf(version, course)))
        await using (var unzipped = new GZipStream(file, CompressionMode.Decompress))
        await using (var reader = new TarReader(unzipped))
        await using (var zipped = new GZipStream(copy, CompressionLevel.Fastest, leaveOpen: true))
        await using (var writer = new TarWriter(zipped, TarEntryFormat.Ustar))
        {
            while (await reader.GetNextEntryAsync(copyData: true, TestContext.Current.CancellationToken) is { } entry)
            {
                if (entry.Name == fileName)
                {
                    using var text = new StreamReader(entry.DataStream);
                    var before = await text.ReadToEndAsync(TestContext.Current.CancellationToken);
                    var after = change(before);

                    hasChanged = before != after;
                    entry.DataStream = new MemoryStream(Encoding.UTF8.GetBytes(after));
                }

                await writer.WriteEntryAsync(entry, TestContext.Current.CancellationToken);
            }
        }

        Assert.True(hasChanged, fileName + " was not changed.");
        copy.Position = 0;

        return copy;
    }
}
