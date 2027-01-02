namespace CrestApps.OrchardCore.Learning.Moodle.Moves;

/// <summary>
/// Says on the import of a backup which category its course goes in. Without it, the course goes in the category with the
/// name Moodle has for it.
/// </summary>
public sealed class MoodleImportCategory
{
    /// <summary>
    /// Gets or sets the id of the category, or <see langword="null"/> for none.
    /// </summary>
    public string CategoryId { get; set; }
}
