using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Controls;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// Makes the rules of a definition name choices by id. The answer a rule reads holds the ids of the picked choices, so a
/// condition written with a choice's text or value, as an AI model or a person writing JSON tends to, would never hold.
/// </summary>
public static class SurveyRuleChoices
{
    /// <summary>
    /// Rewrites every rule value that is the text or the value of exactly one choice of its question to the choice's id.
    /// "Contains" and "doesn't contain" become "is" and "is not" when they name a whole choice, and "is one of" and "is
    /// none of" when they name several. A value that names no choice, or more than one, stays as it is, for the validator
    /// to report.
    /// </summary>
    /// <param name="definition">The definition, changed in place.</param>
    /// <param name="registry">The question type registry.</param>
    public static void UseIds(SurveyDefinition definition, ISurveyControlRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(registry);

        var questions = SurveyDefinitions.Questions(definition)
            .Select(item => item.Question)
            .Where(question => !string.IsNullOrEmpty(question?.Id))
            .GroupBy(question => question.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        foreach (var rule in SurveyDefinitions.Rules(definition))
        {
            UseIds(definition, registry, questions, rule);
        }
    }

    /// <summary>
    /// Gets the choices the answer to a question holds the ids of. A question of another type may carry a list of choices
    /// too (an AI model writes one for a yes/no question), but its answer is <c>true</c>, a number or a text, so it has none.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <param name="definition">The definition, for the choices the question carries forward.</param>
    /// <param name="registry">The question type registry.</param>
    /// <returns>The choices a rule on the question compares, or none.</returns>
    public static IReadOnlyList<SurveyChoice> AnswerChoices(SurveyQuestion question, SurveyDefinition definition, ISurveyControlRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        return registry.GetControl(question?.ControlType)?.Has(SurveyControlCapabilities.UsesChoices) == true
            ? SurveyChoiceSource.GetChoices(question, definition)
            : [];
    }

    /// <summary>
    /// Gets whether a condition compares the text or the size of the answer to a choice question. The answer holds the ids
    /// of the picked choices, so such a condition never does what it says.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="question">The question the condition reads.</param>
    /// <param name="definition">The definition, for the choices the question carries forward.</param>
    /// <param name="registry">The question type registry.</param>
    /// <returns>Whether the operator can't be used on the question.</returns>
    public static bool ComparesChoiceText(Condition condition, SurveyQuestion question, SurveyDefinition definition, ISurveyControlRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(condition);

        return AnswerChoices(question, definition, registry).Count > 0
            && condition.Operator is ConditionOperator.Contains
                or ConditionOperator.NotContains
                or ConditionOperator.StartsWith
                or ConditionOperator.EndsWith
                or ConditionOperator.GreaterThan
                or ConditionOperator.GreaterThanOrEqual
                or ConditionOperator.LessThan
                or ConditionOperator.LessThanOrEqual
                or ConditionOperator.IsOrUnder
                or ConditionOperator.Between;
    }

    /// <summary>
    /// Gets whether a condition compares a choice question with a value that is the id of none of its choices. The choices
    /// a question carries forward from another one are not checked.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="question">The question the condition reads.</param>
    /// <param name="definition">The definition the question is in.</param>
    /// <param name="registry">The question type registry.</param>
    /// <returns>Whether a value names no choice.</returns>
    public static bool NamesUnknownChoice(Condition condition, SurveyQuestion question, SurveyDefinition definition, ISurveyControlRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(question);

        return ComparesWhole(condition.Operator)
            && string.IsNullOrEmpty(question.ChoicesFrom)
            && AnswerChoices(question, definition, registry).Count > 0
            && (condition.Values ?? []).Any(value => !question.Choices.Any(choice => string.Equals(choice.Id, value, StringComparison.Ordinal)));
    }

    private static bool ComparesWhole(ConditionOperator comparison)
        => comparison is ConditionOperator.Is or ConditionOperator.IsNot or ConditionOperator.IsOneOf or ConditionOperator.IsNoneOf;

    private static void UseIds(SurveyDefinition definition, ISurveyControlRegistry registry, Dictionary<string, SurveyQuestion> questions, ConditionRule rule)
    {
        if (rule is null)
        {
            return;
        }

        foreach (var condition in rule.Conditions ?? [])
        {
            if (condition?.Values is { Count: > 0 }
                && !string.IsNullOrWhiteSpace(condition.Source)
                && questions.TryGetValue(condition.Source.Split('.')[0], out var question))
            {
                UseIds(AnswerChoices(question, definition, registry), condition);
            }
        }

        foreach (var group in rule.Groups ?? [])
        {
            UseIds(definition, registry, questions, group);
        }
    }

    private static void UseIds(IReadOnlyList<SurveyChoice> answerChoices, Condition condition)
    {
        var contains = condition.Operator is ConditionOperator.Contains or ConditionOperator.NotContains;

        if (!contains && !ComparesWhole(condition.Operator))
        {
            return;
        }

        var choices = answerChoices.Where(choice => !string.IsNullOrEmpty(choice?.Id)).ToList();

        if (choices.Count == 0)
        {
            return;
        }

        var ids = condition.Values.Select(value => ChoiceId(choices, value)).ToList();

        // "Contains Daily Grind" on a list of picks means that pick; part of a text ("contains Grind") names no choice.
        if (contains)
        {
            if (ids.TrueForAll(id => id is not null))
            {
                // "Is" compares one value, so several picks need the operators that read them all.
                var picks = ids.Distinct(StringComparer.Ordinal).ToList();
                var one = picks.Count == 1;

                condition.Operator = condition.Operator == ConditionOperator.Contains
                    ? one ? ConditionOperator.Is : ConditionOperator.IsOneOf
                    : one ? ConditionOperator.IsNot : ConditionOperator.IsNoneOf;
                condition.Values = picks;
            }

            return;
        }

        condition.Values = condition.Values.Select((value, index) => ids[index] ?? value).ToList();
    }

    private static string ChoiceId(List<SurveyChoice> choices, string value)
    {
        if (choices.Exists(choice => string.Equals(choice.Id, value, StringComparison.Ordinal)))
        {
            return value;
        }

        var wanted = value?.Trim();

        if (string.IsNullOrEmpty(wanted))
        {
            return null;
        }

        // Two choices with the same text can't be told apart, and "1" may be the text of one choice and the export value of
        // another, so a value that names more than one choice names none. A removed choice, kept for the answers that hold
        // it, is named only when no choice still offered is.
        var named = choices.Where(choice => IsNamed(choice.Value) || IsNamed(choice.Text)).ToList();
        var found = named.Exists(choice => !choice.Retired) ? named.FindAll(choice => !choice.Retired) : named;

        return found.Count == 1 ? found[0].Id : null;

        bool IsNamed(string name)
            => string.Equals(name?.Trim(), wanted, StringComparison.OrdinalIgnoreCase);
    }
}
