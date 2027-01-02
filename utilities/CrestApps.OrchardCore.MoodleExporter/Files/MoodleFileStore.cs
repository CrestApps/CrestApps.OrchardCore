namespace CrestApps.OrchardCore.MoodleExporter.Files;

/// <summary>
/// The files of Moodle, each kept once under the hash of its content.
/// </summary>
/// <param name="folder">The folder, usually <c>filedir</c> in the moodledata folder.</param>
internal sealed class MoodleFileStore(string folder)
{
    private static readonly HashSet<string> _activities = new(StringComparer.Ordinal) { "mod_forum", "mod_glossary", "mod_data", "mod_wiki", "mod_workshop" };

    /// <summary>
    /// Gets the path of a file.
    /// </summary>
    /// <param name="contentHash">The hash of its content.</param>
    /// <returns>The path.</returns>
    public string GetPath(string contentHash)
        => Path.Combine(folder, contentHash[..2], contentHash[2..4], contentHash);

    /// <summary>
    /// Gets whether a file came from a person, or is a badge. The files of the courses themselves are in the course backups.
    /// </summary>
    /// <param name="row">The row of the file.</param>
    /// <returns><see langword="true"/> when its content goes into the package.</returns>
    public static bool IsNeeded(IDictionary<string, string> row)
    {
        var component = row["component"] ?? string.Empty;
        var area = row["filearea"] ?? string.Empty;

        return component is "user" or "badges"
            || component.StartsWith("assignsubmission", StringComparison.Ordinal)
            || component.StartsWith("assignfeedback", StringComparison.Ordinal)
            || (component == "question" && area.StartsWith("response", StringComparison.Ordinal))
            || (_activities.Contains(component) && area != "intro");
    }
}
