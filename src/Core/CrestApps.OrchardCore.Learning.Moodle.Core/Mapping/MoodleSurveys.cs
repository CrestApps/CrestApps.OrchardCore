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
                    var options = (separator >= 0 ? presentation[(separator + PresentationSeparator.Length)..] : presentation)
                        .Split('|')
                        .Select(option => option.Contains(RatedSeparator, StringComparison.Ordinal) ? option[(option.IndexOf(RatedSeparator, StringComparison.Ordinal) + RatedSeparator.Length)..] : option)
                        .Select(MoodleQuestionMapper.Plain)
                        .Where(option => option.Length > 0)
                        .ToList();

                    if (options.Count > 0)
                    {
                        survey.Questions.Add(new MoodleSurveyQuestion(text, kind, options, required));
                    }

                    break;

                case "numeric":
                    var range = presentation.Split('|');

                    survey.Questions.Add(new MoodleSurveyQuestion(text, MoodleSurveyQuestionKind.Number, [], required)
                    {
                        Min = Number(range[0]),
                        Max = range.Length > 1 ? Number(range[1]) : null,
                    });
                    break;

                case "textarea" or "textfield":
                    survey.Questions.Add(new MoodleSurveyQuestion(text, MoodleSurveyQuestionKind.Text, [], required));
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
            // Moodle: publish 0 shows the totals without names.
            Anonymous = choice.Get("publish") != "1",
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

        var options = choice.RecordsOf("option").Select(option => MoodleQuestionMapper.Plain(Value(option, "text"))).Where(option => option.Length > 0).ToList();

        survey.Questions.Add(new MoodleSurveyQuestion(
            string.IsNullOrEmpty(question) ? choice.Name : question,
            choice.Get("allowmultiple") == "1" ? MoodleSurveyQuestionKind.MultipleChoice : MoodleSurveyQuestionKind.SingleChoice,
            options,
            true));

        return survey;
    }

    private static string Value(IDictionary<string, string> record, string name)
        => record.TryGetValue(name, out var value) ? value : null;

    private static decimal? Number(string value)
        => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static DateTime? Time(string value)
        => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
            : null;
}
