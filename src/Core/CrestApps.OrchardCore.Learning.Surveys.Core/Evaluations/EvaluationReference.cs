namespace CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;

/// <summary>
/// What the survey invitation of an evaluation is for: a rule, a learner and one completion. It is the invitation's
/// reference, so each completion is asked about once, and the earlier invitations about the same learner can be counted.
/// </summary>
internal static class EvaluationReference
{
    /// <summary>
    /// Makes the reference.
    /// </summary>
    /// <param name="ruleId">The rule.</param>
    /// <param name="learnerId">The learner's user id.</param>
    /// <param name="enrollmentId">The completed enrollment.</param>
    /// <returns>The reference.</returns>
    public static string For(string ruleId, string learnerId, string enrollmentId)
        => About(ruleId, learnerId) + enrollmentId;

    /// <summary>
    /// Gets how the references of a rule about a learner start.
    /// </summary>
    /// <param name="ruleId">The rule.</param>
    /// <param name="learnerId">The learner's user id.</param>
    /// <returns>The start of the references.</returns>
    public static string About(string ruleId, string learnerId)
        => $"evaluation/{ruleId}/{learnerId}/";
}
