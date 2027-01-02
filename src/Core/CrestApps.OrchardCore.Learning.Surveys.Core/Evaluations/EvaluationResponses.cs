namespace CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;

/// <summary>
/// What the response to an evaluation carries, so it can be traced back to the rule that asked for it.
/// </summary>
public static class EvaluationResponses
{
    /// <summary>
    /// The response property that holds the id of the rule (identified responses only).
    /// </summary>
    public const string RuleIdProperty = "EvaluationRuleId";

    /// <summary>
    /// The response property a manager's response has when the manager was told that the learner can read it.
    /// </summary>
    public const string SharedProperty = "EvaluationShared";
}
