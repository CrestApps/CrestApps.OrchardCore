using System.Globalization;
using System.Net;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// Turns a reply to a feedback or a choice into the answers of a response.
/// </summary>
internal static class MoodleReplyMapper
{
    /// <summary>
    /// Gets what a feedback or a choice asks.
    /// </summary>
    /// <param name="activity">The activity.</param>
    /// <returns>The questions, or <see langword="null"/> for another activity.</returns>
    public static MoodleSurvey Read(MoodleActivity activity)
        => activity?.ModuleName switch
        {
            "feedback" => MoodleSurveys.FromFeedback(activity),
            "choice" => MoodleSurveys.FromChoice(activity),
            _ => null,
        };

    /// <summary>
    /// Gives a response the answers of a reply. They are kept as text when the survey here doesn't have the same
    /// questions any more.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="reply">The reply.</param>
    /// <param name="survey">What was asked in Moodle.</param>
    /// <param name="definition">The survey as it is published.</param>
    /// <returns>Whether they are answers to the questions of the survey.</returns>
    public static bool Apply(SurveyResponse response, MoodleRecord reply, MoodleSurvey survey, SurveyDefinition definition)
    {
        var page = (definition?.Pages ?? []).FirstOrDefault(page => page.Questions.Count > 0);
        var answers = new Dictionary<string, SurveyAnswer>(StringComparer.Ordinal);
        var texts = new List<SurveyTranscriptEntry>();
        var isSame = page is not null;

        foreach (var (index, question) in survey.Questions.Index())
        {
            var value = reply.Get(MoodleSurveyReplies.Answer + question.SourceId);
            var options = GetOptions(question, value);

            texts.Add(new SurveyTranscriptEntry { Question = question.Text, Answer = GetText(question, value, options) });

            if (GetAnswer(index, question, value, options) is not { } answer)
            {
                continue;
            }

            answer.AnsweredUtc = response.CompletedUtc ?? default;
            answers[MoodleSurveys.GetQuestionId(index)] = answer;
            isSame = isSame && Takes(page.Questions.FirstOrDefault(other => other.Id == MoodleSurveys.GetQuestionId(index)), question, answer);
        }

        if (!isSame)
        {
            response.Transcript = texts;

            return false;
        }

        response.Answers = answers;
        response.PagePath = [page.Id];
        response.CurrentPageId = page.Id;
        response.Plan = new SurveyResponsePlan
        {
            PageOrder = [page.Id],
            QuestionOrder = { [page.Id] = [.. page.Questions.Select(question => question.Id)] },
            ScreenPages = { [page.Id] = page.Id },
        };

        return true;
    }

    /// <summary>
    /// Gets the answers of a reply as one text, to compare it with a response.
    /// </summary>
    /// <param name="reply">The reply.</param>
    /// <param name="survey">What was asked.</param>
    /// <returns>A text for each question, or <see langword="null"/> for one without an answer.</returns>
    public static IReadOnlyList<string> Describe(MoodleRecord reply, MoodleSurvey survey)
        =>
        [
            .. survey.Questions.Select(question =>
            {
                var value = reply.Get(MoodleSurveyReplies.Answer + question.SourceId);

                return GetText(question, value, GetOptions(question, value));
            }),
        ];

    /// <summary>
    /// Gets the answers of a response as the same texts.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="survey">What was asked in Moodle.</param>
    /// <returns>A text for each question, or <see langword="null"/> for one without an answer.</returns>
    public static IReadOnlyList<string> Describe(SurveyResponse response, MoodleSurvey survey)
        => response.Transcript.Count > 0
            ? [.. response.Transcript.Select(entry => entry.Answer)]
            :
            [
                .. survey.Questions.Select((question, index) => response.Answers.GetValueOrDefault(MoodleSurveys.GetQuestionId(index)) is not { } answer ? null
                    : question.Kind switch
                    {
                        MoodleSurveyQuestionKind.Number => answer.Number?.ToString("0.#####", CultureInfo.InvariantCulture),
                        MoodleSurveyQuestionKind.Text => answer.Values.FirstOrDefault(),
                        _ => string.Join("; ", question.Options.Where((_, option) => answer.Values.Contains(MoodleSurveys.GetChoiceId(index, option)))),
                    }),
            ];

    private static SurveyAnswer GetAnswer(int index, MoodleSurveyQuestion question, string value, List<int> options)
        => question.Kind switch
        {
            MoodleSurveyQuestionKind.Number => GetNumber(value) is { } number ? new SurveyAnswer { Number = number } : null,
            MoodleSurveyQuestionKind.Text => GetText(value) is { } text ? new SurveyAnswer { Values = [text] } : null,
            _ => options.Count > 0 ? new SurveyAnswer { Values = [.. options.Select(option => MoodleSurveys.GetChoiceId(index, option))] } : null,
        };

    private static bool Takes(SurveyQuestion target, MoodleSurveyQuestion question, SurveyAnswer answer)
        => target is not null && question.Kind switch
        {
            MoodleSurveyQuestionKind.Number => target.ControlType == SurveyControlNames.Number,
            MoodleSurveyQuestionKind.Text => target.ControlType is SurveyControlNames.LongText or SurveyControlNames.ShortText,
            MoodleSurveyQuestionKind.MultipleChoice => target.ControlType == SurveyControlNames.MultipleChoice && answer.Values.TrueForAll(id => target.Choices.Exists(choice => choice.Id == id)),
            _ => target.ControlType == SurveyControlNames.SingleChoice && answer.Values.TrueForAll(id => target.Choices.Exists(choice => choice.Id == id)),
        };

    // The places of the chosen options among those that were kept.
    private static List<int> GetOptions(MoodleSurveyQuestion question, string value)
        => question.Kind is MoodleSurveyQuestionKind.Number or MoodleSurveyQuestionKind.Text
            ? []
            :
            [
                .. (value ?? string.Empty)
                    .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(source => question.OptionSources.ToList().IndexOf(source))
                    .Where(option => option >= 0)
                    .Distinct()
                    .Order(),
            ];

    private static string GetText(MoodleSurveyQuestion question, string value, List<int> options)
        => question.Kind switch
        {
            MoodleSurveyQuestionKind.Number => GetNumber(value)?.ToString("0.#####", CultureInfo.InvariantCulture),
            MoodleSurveyQuestionKind.Text => GetText(value),
            _ => options.Count > 0 ? string.Join("; ", options.Select(option => question.Options[option])) : null,
        };

    private static decimal? GetNumber(string value)
        => decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    // Moodle keeps what people typed with its special signs written for HTML.
    private static string GetText(string value)
        => string.IsNullOrWhiteSpace(value) ? null : WebUtility.HtmlDecode(value).ReplaceLineEndings("\n").Trim();
}
