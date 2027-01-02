namespace CrestApps.OrchardCore.Learning.Surveys.Models;

/// <summary>
/// Who answers the survey of an evaluation rule.
/// </summary>
public enum EvaluationRespondent
{
    /// <summary>
    /// The person who completed the course.
    /// </summary>
    Learner,

    /// <summary>
    /// The manager on the learner's staff record. Nobody is asked when they have none.
    /// </summary>
    Manager,
}
