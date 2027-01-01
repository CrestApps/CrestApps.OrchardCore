using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Moodle;

/// <summary>
/// The permissions of Learning Moodle.
/// </summary>
public static class MoodlePermissions
{
    /// <summary>
    /// Move a Moodle site here. It creates people, gives them roles and writes their records, so no role has it until an
    /// administrator gives it.
    /// </summary>
    public static readonly Permission MoveFromMoodle = new(
        "MoveFromMoodle",
        LocalizationSource.Create("Move people, courses and records from Moodle", typeof(MoodlePermissions)),
        isSecurityCritical: true);
}
