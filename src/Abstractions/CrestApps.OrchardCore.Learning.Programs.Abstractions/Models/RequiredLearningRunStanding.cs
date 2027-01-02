namespace CrestApps.OrchardCore.Learning.Programs.Models;

/// <summary>
/// How far a person already is with what a rule requires, when the rule runs.
/// </summary>
public enum RequiredLearningRunStanding
{
    /// <summary>
    /// They have nothing yet: the run enrolls them and tells them.
    /// </summary>
    ToStart,

    /// <summary>
    /// They are enrolled already: the run only tells them that it is required.
    /// </summary>
    Assigned,

    /// <summary>
    /// They completed it before: the run marks it completed and tells them nothing.
    /// </summary>
    Completed,
}
