using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// The risk questionnaire of changes, under <b>Settings &gt; Service Desk</b>: the questions a change answers, the
/// points each matching rule adds, and the scores from which a change is of medium, high or critical risk.
/// </summary>
public sealed class ChangeRiskSettings
{
    /// <summary>
    /// Gets or sets the questions.
    /// </summary>
    public List<ChangeRiskQuestion> Questions { get; set; } = [];

    /// <summary>
    /// Gets or sets the weights: each rule that the answers meet adds its points.
    /// </summary>
    public List<ChangeRiskWeight> Weights { get; set; } = [];

    /// <summary>
    /// Gets or sets the least score of a medium risk change.
    /// </summary>
    public int MediumFrom { get; set; } = 3;

    /// <summary>
    /// Gets or sets the least score of a high risk change.
    /// </summary>
    public int HighFrom { get; set; } = 6;

    /// <summary>
    /// Gets or sets the least score of a critical risk change.
    /// </summary>
    public int CriticalFrom { get; set; } = 9;

    /// <summary>
    /// Gets the questionnaire a site starts with.
    /// </summary>
    /// <returns>The settings.</returns>
    public static ChangeRiskSettings CreateDefault()
        => new()
        {
            Questions =
            [
                new ChangeRiskQuestion { Key = "outage", Text = "Does the change cause an outage?", Choices = ["No", "Yes"] },
                new ChangeRiskQuestion { Key = "tested", Text = "Was it tested before?", Choices = ["Yes", "No"] },
                new ChangeRiskQuestion { Key = "backout", Text = "Can it be backed out?", Choices = ["Yes", "No"] },
                new ChangeRiskQuestion { Key = "reach", Text = "Who does it affect?", Choices = ["One team", "Several teams", "Everyone"] },
            ],
            Weights =
            [
                ChangeRiskWeight.When("outage", "Yes", 3),
                ChangeRiskWeight.When("tested", "No", 3),
                ChangeRiskWeight.When("backout", "No", 3),
                ChangeRiskWeight.When("reach", "Several teams", 1),
                ChangeRiskWeight.When("reach", "Everyone", 3),
            ],
        };
}

/// <summary>
/// A question of the risk questionnaire.
/// </summary>
public sealed class ChangeRiskQuestion
{
    /// <summary>
    /// Gets or sets the question's key, which the rules and the answers name.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the question.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the answers a person picks from.
    /// </summary>
    public List<string> Choices { get; set; } = [];
}

/// <summary>
/// The points a rule of the risk questionnaire adds when the answers meet it.
/// </summary>
public sealed class ChangeRiskWeight
{
    /// <summary>
    /// Gets or sets the rule, read over the answers by question key.
    /// </summary>
    public ConditionRule Rule { get; set; } = new();

    /// <summary>
    /// Gets or sets the points.
    /// </summary>
    public int Points { get; set; }

    /// <summary>
    /// Makes a weight whose rule is one answer to one question.
    /// </summary>
    /// <param name="question">The question's key.</param>
    /// <param name="answer">The answer.</param>
    /// <param name="points">The points.</param>
    /// <returns>The weight.</returns>
    public static ChangeRiskWeight When(string question, string answer, int points)
        => new()
        {
            Rule = new ConditionRule { Conditions = [new Condition { Source = question, Operator = ConditionOperator.Is, Values = [answer] }] },
            Points = points,
        };
}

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
