using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Controls.Ranking;

/// <summary>
/// Scores a ranking against the right order (the key's right choice ids, or the designed order of the items, following
/// carried-forward items), with partial credit for items in their right place. Only the items the respondent could rank
/// count: an item a rule hid, or a carried-forward item the earlier answer doesn't allow, is left out of the right
/// order and the others keep their order. With "Items to rank" set, the first that many items of that order are the key.
/// </summary>
public sealed class RankingScorer : SurveyControlScorerBase
{
    /// <inheritdoc />
    public override string ControlType => SurveyControlNames.Ranking;

    /// <inheritdoc />
    public override bool AnswerKeyIsOrder => true;

    /// <inheritdoc />
    public override SurveyScoreResult Score(SurveyQuestion question, SurveyAnswer answer, SurveyScoringContext context)
    {
        ArgumentNullException.ThrowIfNull(question);

        var max = MaxPoints(question, context);
        var key = RightOrder(question, context);
        var given = answer?.Values ?? [];

        if (key.Count == 0)
        {
            return SurveyScoreResult.Of(0, max);
        }

        var right = key.Where((id, index) => index < given.Count && string.Equals(given[index], id, StringComparison.Ordinal)).Count();
        var allRight = right == key.Count && given.Count == key.Count;

        if (question.Scoring?.PartialCredit != true)
        {
            return SurveyScoreResult.Of(allRight ? max : 0, max);
        }

        return new SurveyScoreResult { Points = SurveyScoringMath.Points(max * right / key.Count, max), MaxPoints = max, Correct = allRight };
    }

    /// <inheritdoc />
    protected override string RightAnswer(SurveyQuestion question, SurveyScoringContext context)
        => ChoiceTexts(question, RightOrder(question, context), context?.Definition);

    // The right order of the items the respondent ranks: only the items shown (when the context knows them), and with
    // "Items to rank" set, only its first items, since the respondent ranks no more than that many.
    private static List<string> RightOrder(SurveyQuestion question, SurveyScoringContext context)
    {
        var order = question.Scoring?.CorrectChoiceIds is { Count: > 0 } key
            ? key.ToList()
            : SurveyChoiceSource.GetChoices(question, context?.Definition).Where(choice => choice is not null && !choice.Retired).Select(choice => choice.Id).ToList();

        if (context?.ShownChoiceIds is { Count: > 0 } shown)
        {
            var items = shown.ToHashSet(StringComparer.Ordinal);

            order = order.Where(items.Contains).ToList();
        }

        return question.GetSettings<RankingSettings>().MaxRanked is int maxRanked and > 0 && order.Count > maxRanked
            ? order.Take(maxRanked).ToList()
            : order;
    }
}
