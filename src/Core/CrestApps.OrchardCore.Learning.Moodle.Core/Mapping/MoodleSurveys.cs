using System.Globalization;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Reads Moodle feedbacks and choices as surveys. A feedback's choice items (radio, check boxes, drop-down, rated) become
/// choice questions, its text and text area items written answers, its number items numbers; labels, information and page breaks show
/// nothing to answer and are left out, and anything else (a captcha) is reported.
/// </summary>
public static class MoodleSurveys
{
    private const string PresentationSeparator = ">>>>>";
    private const string RatedSeparator = "####";
    private const string LayoutSeparator = "<<<<<";

    /// <summary>
    /// Reads a feedback.
    /// </summary>
    /// <param name="feedback">The activity.</param>
    /// <returns>The survey.</returns>
    public static MoodleSurvey FromFeedback(MoodleActivity feedback)
    {
        ArgumentNullException.ThrowIfNull(feedback);

        var survey = new MoodleSurvey
        {
            // Moodle: 1 anonymous, 2 with the learners' names.
            Anonymous = feedback.Get("anonymous") == "1",
            AllowChangeAnswer = feedback.Get("multiple_submit") == "1",
            CloseUtc = Time(feedback.Get("timeclose")),
            Results = MoodleSurveyResults.Never,
        };

        foreach (var item in feedback.RecordsOf("item"))
        {
            var type = Value(item, "typ");
            var text = MoodleQuestionMapper.Plain(Value(item, "name"));
            var required = Value(item, "required") == "1";
            var presentation = Value(item, "presentation") ?? string.Empty;

            switch (type)
            {
                case "multichoice" or "multichoicerated":
                    var separator = presentation.IndexOf(PresentationSeparator, StringComparison.Ordinal);
                    var kind = separator > 0 && presentation[0] == 'c' ? MoodleSurveyQuestionKind.MultipleChoice : MoodleSurveyQuestionKind.SingleChoice;
                    var texts = separator >= 0 ? presentation[(separator + PresentationSeparator.Length)..] : presentation;
                    var layout = texts.IndexOf(LayoutSeparator, StringComparison.Ordinal);
                    var options = (layout >= 0 ? texts[..layout] : texts)
                        .Split('|')
                        .Select(option => option.Contains(RatedSeparator, StringComparison.Ordinal) ? option[(option.IndexOf(RatedSeparator, StringComparison.Ordinal) + RatedSeparator.Length)..] : option)
                        .Select((option, index) => (Text: MoodleQuestionMapper.Plain(option), Source: (index + 1).ToString(CultureInfo.InvariantCulture)))
                        .Where(option => option.Text.Length > 0)
                        .ToList();

                    if (options.Count > 0)
                    {
                        survey.Questions.Add(new MoodleSurveyQuestion(text, kind, [.. options.Select(option => option.Text)], required)
                        {
                            SourceId = Value(item, "id"),
                            OptionSources = [.. options.Select(option => option.Source)],
                        });
                    }

                    break;

                case "numeric":
                    var range = presentation.Split('|');

                    survey.Questions.Add(new MoodleSurveyQuestion(text, MoodleSurveyQuestionKind.Number, [], required)
                    {
                        SourceId = Value(item, "id"),
                        Min = Number(range[0]),
                        Max = range.Length > 1 ? Number(range[1]) : null,
                    });
                    break;

                case "textarea" or "textfield":
                    survey.Questions.Add(new MoodleSurveyQuestion(text, MoodleSurveyQuestionKind.Text, [], required) { SourceId = Value(item, "id") });
                    break;

                case "label" or "info" or "pagebreak":
                    break;

                default:
                    survey.Skipped.Add(type ?? "?");
                    break;
            }
        }

        return survey;
    }

    /// <summary>
    /// Reads a choice.
    /// </summary>
    /// <param name="choice">The activity.</param>
    /// <returns>The survey of one question.</returns>
    public static MoodleSurvey FromChoice(MoodleActivity choice)
    {
        ArgumentNullException.ThrowIfNull(choice);

        var question = MoodleQuestionMapper.Plain(choice.Get("intro"));
        var survey = new MoodleSurvey
        {
            // Moodle's "anonymous results" only hides the names from other learners, who never see them here.
            // Teachers always read who chose what.
            AllowChangeAnswer = choice.Get("allowupdate") == "1",
            CloseUtc = Time(choice.Get("timeclose")),
            Results = choice.Get("showresults") switch
            {
                "1" => MoodleSurveyResults.AfterAnswer,
                "2" => MoodleSurveyResults.AfterClose,
                "3" => MoodleSurveyResults.Always,
                _ => MoodleSurveyResults.Never,
            },
        };

        var options = choice.RecordsOf("option")
            .Select(option => (Text: MoodleQuestionMapper.Plain(Value(option, "text")), Source: Value(option, "id")))
            .Where(option => option.Text.Length > 0)
            .ToList();

        survey.Questions.Add(new MoodleSurveyQuestion(
            string.IsNullOrEmpty(question) ? choice.Name : question,
            choice.Get("allowmultiple") == "1" ? MoodleSurveyQuestionKind.MultipleChoice : MoodleSurveyQuestionKind.SingleChoice,
            [.. options.Select(option => option.Text)],
            true)
        {
            OptionSources = [.. options.Select(option => option.Source)],
        });

        return survey;
    }

    /// <summary>
    /// Gets the id of a question of the survey a feedback or a choice becomes. It is the same each time the course is
    /// imported, so the answers stay with it.
    /// </summary>
    /// <param name="index">The place of the question in <see cref="MoodleSurvey.Questions"/>, from 0.</param>
    /// <returns>The id.</returns>
    public static string GetQuestionId(int index)
        => "moodle-q" + (index + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Gets the id of a choice of such a question.
    /// </summary>
    /// <param name="index">The place of the question, from 0.</param>
    /// <param name="option">The place of the option, from 0.</param>
    /// <returns>The id.</returns>
    public static string GetChoiceId(int index, int option)
        => GetQuestionId(index) + "-c" + (option + 1).ToString(CultureInfo.InvariantCulture);

    private static string Value(IDictionary<string, string> record, string name)
        => record.TryGetValue(name, out var value) ? value : null;

    private static decimal? Number(string value)
        => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static DateTime? Time(string value)
        => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
            : null;
}
