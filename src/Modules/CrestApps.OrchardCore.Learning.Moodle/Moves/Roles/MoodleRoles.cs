using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

/// <summary>
/// The roles of a source and the courses below its categories.
/// </summary>
internal sealed class MoodleRoles
{
    private const string LearnerArchetype = "student";

    private readonly Dictionary<string, MoodleRecord> _roles;
    private readonly Dictionary<string, List<string>> _courses;

    private MoodleRoles(Dictionary<string, MoodleRecord> roles, Dictionary<string, List<string>> courses)
    {
        _roles = roles;
        _courses = courses;
    }

    /// <summary>
    /// Reads them, once for a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The roles.</returns>
    public static Task<MoodleRoles> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync("roles", ReadAsync);

    /// <summary>
    /// Finds a role.
    /// </summary>
    /// <param name="id">The id of the role in Moodle.</param>
    /// <returns>The role, or <see langword="null"/>.</returns>
    public MoodleRecord Find(string id)
        => id is null ? null : _roles.GetValueOrDefault(id);

    /// <summary>
    /// Gets the courses in a category and in the ones below it.
    /// </summary>
    /// <param name="categoryId">The category in Moodle.</param>
    /// <returns>The courses in Moodle.</returns>
    public IReadOnlyList<string> GetCourses(string categoryId)
        => _courses.GetValueOrDefault(categoryId) ?? [];

    /// <summary>
    /// Gets whether a role is the one of learners.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <returns><see langword="true"/> if it is.</returns>
    public static bool IsLearner(MoodleRecord role)
        => role.Get("archetype") == LearnerArchetype;

    private static async Task<MoodleRoles> ReadAsync(IMoodleRecordSource source)
    {
        var roles = new Dictionary<string, MoodleRecord>(StringComparer.Ordinal);
        var parents = new Dictionary<string, string>(StringComparer.Ordinal);
        var courses = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        await foreach (var role in source.ReadAsync(MoodleTables.Roles))
        {
            roles.TryAdd(role.Id, role);
        }

        await foreach (var category in source.ReadAsync(MoodleTables.CourseCategories))
        {
            parents.TryAdd(category.Id, category.Get("parent"));
        }

        await foreach (var course in source.ReadAsync(MoodleTables.Courses))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);

            for (var category = course.Get("category"); !string.IsNullOrEmpty(category) && seen.Add(category); category = parents.GetValueOrDefault(category))
            {
                if (!courses.TryGetValue(category, out var below))
                {
                    courses[category] = below = [];
                }

                below.Add(course.Id);
            }
        }

        return new MoodleRoles(roles, courses);
    }
}
