using CrestApps.OrchardCore.Conditions;

namespace CrestApps.OrchardCore.Tickets.Changes.Services;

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
