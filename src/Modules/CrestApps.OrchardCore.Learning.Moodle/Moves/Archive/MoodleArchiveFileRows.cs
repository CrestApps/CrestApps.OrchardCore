using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

/// <summary>
/// Reads the rows of files.
/// </summary>
internal static class MoodleArchiveFileRows
{
    /// <summary>
    /// Reads the name and place of a file.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <returns>The file.</returns>
    public static MoodleFile ToFile(MoodleRecord row)
        => new() { Id = row.Id, FileName = row.Get("filename"), FilePath = row.Get("filepath"), ContentHash = row.Get("contenthash") };
}
