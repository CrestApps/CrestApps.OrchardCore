namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

/// <summary>
/// The questions about roles and what can be answered.
/// </summary>
internal static class MoodleRoleAnswers
{
    /// <summary>
    /// The site role of instructors and assistants.
    /// </summary>
    public const string InstructorRole = "staff:instructors";

    /// <summary>
    /// The site role of graders and observers.
    /// </summary>
    public const string GraderRole = "staff:graders";

    /// <summary>
    /// Nothing comes of the role.
    /// </summary>
    public const string None = "none";

    /// <summary>
    /// The person becomes an administrator.
    /// </summary>
    public const string Yes = "yes";

    /// <summary>
    /// Starts the answer that names a site role. It keeps a role named 'none' apart from the answer.
    /// </summary>
    public const string RolePrefix = "role:";

    /// <summary>
    /// Gets the question about a role on a level.
    /// </summary>
    /// <param name="level">The level, one of <see cref="MoodleContextLevels"/>.</param>
    /// <param name="role">The short name of the role in Moodle.</param>
    /// <returns>The key.</returns>
    public static string ForRole(string level, string role)
        => $"role:{level}:{role}";

    /// <summary>
    /// Gets the question whether a person becomes an administrator.
    /// </summary>
    /// <param name="personId">The person in Moodle.</param>
    /// <returns>The key.</returns>
    public static string ForAdministrator(string personId)
        => "admin:" + personId;

    /// <summary>
    /// Gets the site role an answer names.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The role, or <see langword="null"/> when it names none.</returns>
    public static string GetSiteRole(string answer)
        => answer?.StartsWith(RolePrefix, StringComparison.Ordinal) == true ? answer[RolePrefix.Length..] : null;
}
