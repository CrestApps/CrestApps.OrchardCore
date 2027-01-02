using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;

/// <summary>
/// What the assignments of a source say about the work in them: their settings, how they are graded, and the groups.
/// </summary>
internal sealed class MoodleAssignmentRows
{
    private readonly Dictionary<string, MoodleRecord> _assignments = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MoodleRecord> _gradeItems = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the people of each group. It is empty when no assignment takes the work of teams.
    /// </summary>
    public ILookup<string, string> Groups { get; private set; } = Enumerable.Empty<string>().ToLookup(id => id, StringComparer.Ordinal);

    /// <summary>
    /// Gets the assignments of a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The assignments.</returns>
    public static Task<MoodleAssignmentRows> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync(nameof(MoodleAssignmentRows), ReadAsync);

    /// <summary>
    /// Finds the settings of an assignment.
    /// </summary>
    /// <param name="moduleId">The course module.</param>
    /// <returns>Its row, or <see langword="null"/>.</returns>
    public MoodleRecord Find(string moduleId)
        => _assignments.GetValueOrDefault(moduleId ?? string.Empty);

    /// <summary>
    /// Gets whether the work of an assignment is that of a team.
    /// </summary>
    /// <param name="moduleId">The course module.</param>
    /// <returns><see langword="true"/> if it is.</returns>
    public bool IsOfTeams(string moduleId)
        => Find(moduleId)?.GetFlag("teamsubmission") == true;

    /// <summary>
    /// Gets the lowest and the highest grade of an assignment. A scale counts its words.
    /// </summary>
    /// <param name="moduleId">The course module.</param>
    /// <returns>Both, and whether they are points; <see langword="null"/> when the assignment is not graded.</returns>
    public (decimal Minimum, decimal Maximum, bool IsPoints)? GetRange(string moduleId)
    {
        if (Find(moduleId)?.GetDecimal("grade") is not { } grade || grade == 0)
        {
            return null;
        }

        if (grade > 0)
        {
            return (0, grade, true);
        }

        // Moodle writes a scale down as its negative number. The gradebook knows how many words it has.
        return _gradeItems.GetValueOrDefault(moduleId)?.GetDecimal("grademax") is { } words && words > 1 ? (1, words, false) : null;
    }

    /// <summary>
    /// Gets the scores the gradebook has for assignments. Only a grade with a penalty needs them, as they have it taken
    /// off.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The percentages by course module and person.</returns>
    public static Task<Dictionary<(string ModuleId, string UserId), decimal>> GetScoresAsync(IMoodleRecordSource source)
        => source.RememberAsync("assignment scores", async source =>
        {
            var rows = await GetAsync(source);
            var items = rows._gradeItems.ToDictionary(item => item.Value.Id, item => item.Key, StringComparer.Ordinal);
            var scores = new Dictionary<(string, string), decimal>();

            await foreach (var grade in source.ReadAsync(MoodleTables.Grades))
            {
                if (items.TryGetValue(grade.Get("itemid") ?? string.Empty, out var moduleId) &&
                    rows.GetRange(moduleId) is { } range &&
                    grade.GetDecimal("finalgrade") is { } points)
                {
                    scores[(moduleId, grade.Get("userid") ?? string.Empty)] = (points - range.Minimum) / (range.Maximum - range.Minimum) * 100m;
                }
            }

            return scores;
        });

    private static async Task<MoodleAssignmentRows> ReadAsync(IMoodleRecordSource source)
    {
        var rows = new MoodleAssignmentRows();

        await foreach (var assignment in source.ReadAsync(MoodleTables.Assignments))
        {
            rows._assignments.TryAdd(assignment.Get("coursemoduleid") ?? string.Empty, assignment);
        }

        await foreach (var item in source.ReadAsync(MoodleTables.GradeItems))
        {
            if (item.Get("itemmodule") == "assign" && item.GetNumber("itemnumber") == 0 && item.Get("coursemoduleid") is { } moduleId)
            {
                rows._gradeItems.TryAdd(moduleId, item);
            }
        }

        if (rows._assignments.Values.Any(assignment => assignment.GetFlag("teamsubmission")))
        {
            var members = new List<MoodleRecord>();

            await foreach (var member in source.ReadAsync(MoodleTables.GroupMembers))
            {
                members.Add(member);
            }

            rows.Groups = members.ToLookup(member => member.Get("groupid") ?? string.Empty, member => member.Get("userid"), StringComparer.Ordinal);
        }

        return rows;
    }
}
