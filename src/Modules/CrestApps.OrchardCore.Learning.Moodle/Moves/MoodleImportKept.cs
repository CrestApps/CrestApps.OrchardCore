namespace CrestApps.OrchardCore.Learning.Moodle.Moves;

/// <summary>
/// Says on the import of a backup, by a move that imported the course before, what it leaves as it is: what was not
/// changed in Moodle since, and what somebody changed or deleted here. Without it, everything in the backup is imported.
/// </summary>
public sealed class MoodleImportKept
{
    /// <summary>
    /// Gets or sets where the course and the items that are left alone come from, as on <c>CourseItemPart</c>.
    /// </summary>
    public IList<string> Sources { get; set; } = [];
}
