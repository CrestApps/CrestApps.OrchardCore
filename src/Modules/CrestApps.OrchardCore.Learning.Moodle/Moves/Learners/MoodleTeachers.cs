using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;

/// <summary>
/// The people who are in a course of Moodle to teach it: Moodle enrols them like learners, and only their roles tell.
/// </summary>
internal sealed class MoodleTeachers
{
    private readonly MoodleRoles _roles;
    private readonly Dictionary<(string CourseId, string PersonId), HashSet<string>> _rolesOf;

    private MoodleTeachers(MoodleRoles roles, Dictionary<(string CourseId, string PersonId), HashSet<string>> rolesOf)
    {
        _roles = roles;
        _rolesOf = rolesOf;
    }

    /// <summary>
    /// Reads them, once for a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The people who teach.</returns>
    public static Task<MoodleTeachers> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync("teachers", async source =>
        {
            var rolesOf = new Dictionary<(string, string), HashSet<string>>();

            await foreach (var assignment in source.ReadAsync(MoodleTables.RoleAssignments))
            {
                if (assignment.Get("contextlevel") != MoodleContextLevels.Course)
                {
                    continue;
                }

                var key = (assignment.Get("instanceid"), assignment.Get("userid"));

                if (!rolesOf.TryGetValue(key, out var roles))
                {
                    rolesOf[key] = roles = new HashSet<string>(StringComparer.Ordinal);
                }

                roles.Add(assignment.Get("roleid"));
            }

            return new MoodleTeachers(await MoodleRoles.GetAsync(source), rolesOf);
        });

    /// <summary>
    /// Gets whether a person only teaches a course. Somebody with both kinds of roles is a learner too.
    /// </summary>
    /// <param name="answers">The answers, which say what a role somebody made up becomes.</param>
    /// <param name="courseId">The course in Moodle.</param>
    /// <param name="personId">The person in Moodle.</param>
    /// <returns><see langword="true"/> if they do.</returns>
    public bool IsTeacher(MoodleAnswers answers, string courseId, string personId)
        => _rolesOf.TryGetValue((courseId, personId), out var roles) && roles.All(role => IsTeaching(answers, _roles.Find(role)));

    private static bool IsTeaching(MoodleAnswers answers, MoodleRecord role)
        => role is not null && !MoodleRoles.IsLearner(role) &&
            (!string.IsNullOrEmpty(role.Get("archetype")) ||
            answers.Get(MoodleRoleAnswers.ForRole(MoodleContextLevels.Course, role.Get("shortname")), MoodleRoleAnswers.None) != MoodleRoleAnswers.None);
}
