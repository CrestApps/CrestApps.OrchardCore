namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

/// <summary>
/// Where a role is given in Moodle.
/// </summary>
internal static class MoodleContextLevels
{
    /// <summary>
    /// The whole site.
    /// </summary>
    public const string Site = "10";

    /// <summary>
    /// A course category with all below it.
    /// </summary>
    public const string Category = "40";

    /// <summary>
    /// A course.
    /// </summary>
    public const string Course = "50";
}
