using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Surveys.Services;

/// <summary>
/// Describes rules in plain words for the logic overview.
/// </summary>
internal sealed class SurveyRuleDescriber
{
    private readonly SurveyDefinition _definition;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyRuleDescriber"/> class.
    /// </summary>
    /// <param name="definition">The definition the rules belong to.</param>
    /// <param name="localizer">The localizer.</param>
    public SurveyRuleDescriber(SurveyDefinition definition, IStringLocalizer localizer)
    {
        _definition = definition;
        S = localizer;
    }

    /// <summary>
    /// Describes the condition of a page, a question, a branch or an ending: its rule, its formula or both.
    /// </summary>
    /// <param name="rule">The rule, or <see langword="null"/>.</param>
    /// <param name="formula">The formula, or <see langword="null"/>.</param>
    /// <returns>The description.</returns>
    public string Describe(ConditionRule rule, string formula)
    {
        if (string.IsNullOrWhiteSpace(formula))
        {
            return Describe(rule);
        }

        var byFormula = S["the formula {0} is true", formula.Trim()];

        if (ConditionRule.IsEmpty(rule))
        {
            return byFormula;
        }

        var parts = Parts(rule);

        // The formula has to hold beside the whole rule, so parts joined by "or" are bracketed: "(a or b) and the formula".
        return (rule.Match == ConditionMatch.Any && parts.Count > 1 ? $"({Join(rule, parts)})" : Join(rule, parts)) + S[" and "] + byFormula;
    }

    /// <summary>
    /// Describes how respondents reach an ending.
    /// </summary>
    /// <param name="ending">The ending.</param>
    /// <returns>The description.</returns>
    public string Describe(SurveyEnding ending)
    {
        ArgumentNullException.ThrowIfNull(ending);

        var title = string.IsNullOrWhiteSpace(ending.Title) ? ending.Name : ending.Title;

        if (ending.IsDefault)
        {
            return S["“{0}” is the default ending.", title];
        }

        if (SurveyEndings.IsConditional(ending))
        {
            var condition = Describe(ending.Condition.Rule, ending.Condition.Formula);

            return ending.Condition.Mode == VisibilityMode.HideWhen
                ? S["“{0}” ends the survey unless {1}.", title, condition]
                : S["“{0}” ends the survey when {1}.", title, condition];
        }

        return SurveyEndings.IsTarget(_definition, ending)
            ? S["“{0}” ends the survey only when a page or a quota goes to it.", title]
            : S["Nobody reaches “{0}”: it has no condition, and no page or quota goes to it.", title];
    }

    /// <summary>
    /// Describes a rule.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The description.</returns>
    public string Describe(ConditionRule rule)
        => ConditionRule.IsEmpty(rule) ? S["always"] : Join(rule, Parts(rule));

    private string Join(ConditionRule rule, List<string> parts)
        => string.Join(rule.Match == ConditionMatch.Any ? S[" or "] : S[" and "], parts);

    private List<string> Parts(ConditionRule rule)
    {
        var parts = rule.Conditions
            .Where(condition => condition is not null && !string.IsNullOrWhiteSpace(condition.Source))
            .Select(Describe)
            .ToList();

        foreach (var group in rule.Groups ?? [])
        {
            if (!ConditionRule.IsEmpty(group))
            {
                parts.Add("(" + Describe(group) + ")");
            }
        }

        return parts;
    }

    private string Describe(Condition condition)
    {
        var (source, question) = SourceLabel(condition.Source);
        var values = string.Join(", ", (condition.Values ?? []).Select(value => ValueLabel(question, value)));

        return condition.Operator switch
        {
            ConditionOperator.Is => S["{0} is {1}", source, values],
            ConditionOperator.IsNot => S["{0} is not {1}", source, values],
            ConditionOperator.IsOneOf => S["{0} is one of {1}", source, values],
            ConditionOperator.IsNoneOf => S["{0} is none of {1}", source, values],
            ConditionOperator.IsEmpty => S["{0} is not answered", source],
            ConditionOperator.IsNotEmpty => S["{0} is answered", source],
            ConditionOperator.Contains => S["{0} contains {1}", source, values],
            ConditionOperator.GreaterThan => S["{0} is greater than {1}", source, values],
            ConditionOperator.LessThan => S["{0} is less than {1}", source, values],
            ConditionOperator.NotContains => S["{0} does not contain {1}", source, values],
            ConditionOperator.StartsWith => S["{0} starts with {1}", source, values],
            ConditionOperator.EndsWith => S["{0} ends with {1}", source, values],
            ConditionOperator.GreaterThanOrEqual => S["{0} is at least {1}", source, values],
            ConditionOperator.LessThanOrEqual => S["{0} is at most {1}", source, values],
            ConditionOperator.Between => S["{0} is between {1}", source, values],
            ConditionOperator.CountAtLeast => S["{0} has at least {1} selected", source, values],
            ConditionOperator.CountAtMost => S["{0} has at most {1} selected", source, values],
            _ => S["{0} {1} {2}", source, condition.Operator.ToString(), values],
        };
    }

    private (string Label, SurveyQuestion Question) SourceLabel(string source)
    {
        if (source.StartsWith("var:", StringComparison.Ordinal))
        {
            return (S["the variable {0}", source.Substring(4)], null);
        }

        if (source.StartsWith("score", StringComparison.Ordinal))
        {
            return (S["the score"], null);
        }

        var parts = source.Split('.', 2);
        var question = SurveyDefinitions.FindQuestion(_definition, parts[0]);

        if (question is null)
        {
            return (S["a removed question"], null);
        }

        var label = string.IsNullOrWhiteSpace(question.Title) ? question.Name : question.Title;

        if (parts.Length == 2 && question.Rows.FirstOrDefault(row => row.Id == parts[1]) is { } row)
        {
            label = $"{label} ({row.Text})";
        }

        return ($"“{label}”", question);
    }

    // Carried-forward choices are those of the question they come from.
    private string ValueLabel(SurveyQuestion question, string value)
        => Core.Controls.SurveyChoiceSource.GetChoices(question, _definition).FirstOrDefault(choice => choice?.Id == value)?.Text ?? value;
}
