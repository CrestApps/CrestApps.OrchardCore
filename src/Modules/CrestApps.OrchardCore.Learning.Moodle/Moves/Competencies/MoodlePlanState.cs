using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Programs.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// Reads a learning plan of a person.
/// </summary>
internal static class MoodlePlanState
{
    private const long Active = 1;
    private const long Complete = 2;

    /// <summary>
    /// Gets the template a plan was made from. Moodle keeps the id elsewhere once the plan stands alone.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The id, or <see langword="null"/> for a plan of one person.</returns>
    public static string GetTemplateId(MoodleRecord plan)
        => new[] { plan.Get("templateid"), plan.Get("origtemplateid") }.FirstOrDefault(id => !string.IsNullOrEmpty(id) && id != "0");

    /// <summary>
    /// Gets the state.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The state, or <see langword="null"/> while the plan is a draft or is reviewed.</returns>
    public static LearningPathState? Get(MoodleRecord plan)
        => plan.GetNumber("status") switch
        {
            Active => LearningPathState.InProgress,
            Complete => LearningPathState.Completed,
            _ => null,
        };
}
