using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// Scores a change's answers to the risk questionnaire: each weight whose rule the answers meet adds its points, and
/// the score falls in a risk level. A question left unanswered reads as empty.
/// </summary>
public static class ChangeRiskCalculator
{
    /// <summary>
    /// Scores answers.
    /// </summary>
    /// <param name="settings">The questionnaire.</param>
    /// <param name="answers">The answers, by question key.</param>
    /// <returns>The score and the risk.</returns>
    public static (int Score, ChangeRisk Risk) Calculate(ChangeRiskSettings settings, IReadOnlyDictionary<string, string> answers)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var score = 0;

        foreach (var weight in settings.Weights ?? [])
        {
            if (weight?.Rule is null || ConditionRule.IsEmpty(weight.Rule))
            {
                continue;
            }

            if (ConditionEvaluator.IsMet(weight.Rule, key => answers?.TryGetValue(key, out var answer) == true && !string.IsNullOrEmpty(answer)
                ? new ConditionValue([answer])
                : ConditionValue.Empty))
            {
                score += weight.Points;
            }
        }

        return (score, RiskOf(settings, score));
    }

    /// <summary>
    /// Gets the risk of a score.
    /// </summary>
    /// <param name="settings">The questionnaire.</param>
    /// <param name="score">The score.</param>
    /// <returns>The risk.</returns>
    public static ChangeRisk RiskOf(ChangeRiskSettings settings, int score)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return score >= settings.CriticalFrom ? ChangeRisk.Critical
            : score >= settings.HighFrom ? ChangeRisk.High
            : score >= settings.MediumFrom ? ChangeRisk.Medium
            : ChangeRisk.Low;
    }
}
