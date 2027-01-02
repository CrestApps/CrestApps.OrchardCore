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
}
