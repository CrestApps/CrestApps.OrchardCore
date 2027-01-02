using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// The answers of a quiz attempt as answers to the questions of the quiz here.
/// </summary>
internal sealed class MoodleMappedAttempt
{
    /// <summary>
    /// Gets the questions in the order they were asked.
    /// </summary>
    public List<SurveyQuestion> Questions { get; } = [];

    /// <summary>
    /// Gets the answers by question.
    /// </summary>
    public Dictionary<string, SurveyAnswer> Answers { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the choices in the order they were shown, by question.
    /// </summary>
    public Dictionary<string, List<string>> ChoiceOrder { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gives a response the answers, when the quiz still has all the questions on one page.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="definition">The quiz as it is published.</param>
    /// <returns>Whether it has.</returns>
    public bool TryApply(SurveyResponse response, SurveyDefinition definition)
    {
        var page = (definition?.Pages ?? []).FirstOrDefault(page => Questions.All(question => page.Questions.Any(other => other.Id == question.Id && other.ControlType == question.ControlType)));

        if (page is null)
        {
            return false;
        }

        response.Answers = Answers;
        response.PagePath = [page.Id];
        response.CurrentPageId = page.Id;
        response.Plan = new SurveyResponsePlan
        {
            PageOrder = [page.Id],
            QuestionOrder = { [page.Id] = [.. Questions.Select(question => question.Id)] },
            ScreenPages = { [page.Id] = page.Id },
            ChoiceOrder = ChoiceOrder,
        };

        return true;
    }
}
