using System.Globalization;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Controls;
using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Surveys.DataSources;

/// <summary>
/// One row per answer value of a completed response (long form): a chosen choice, a number, a date or a text.
/// </summary>
internal sealed class SurveyAnswersDataSet : SurveyResponseChildDataSet
{
    private readonly ISurveyControlRegistry _registry;

    public SurveyAnswersDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        SurveyDataSetAccess access,
        ISurveyVersionCache versions,
        ISurveyControlRegistry registry,
        IStringLocalizer<SurveyAnswersDataSet> S)
        : base(new DataSetDescriptor("SurveyAnswers", S["Survey answers"], S["One row per answer value of a completed response."]), session, authorizationService, access, versions)
    {
        _registry = registry;

        var group = S["Answer"].Value;

        AddValue("ResponseId", S["Response ID"], DataFieldType.Text, group).IsIdentifier = true;
        AddValue("SurveyId", S["Survey ID"], DataFieldType.Text, group).IsIdentifier = true;
        AddValue("VersionNumber", S["Version"], DataFieldType.Integer, group);
        AddValue("QuestionId", S["Question ID"], DataFieldType.Text, group).IsIdentifier = true;
        AddValue("QuestionName", S["Question"], DataFieldType.Text, group);
        AddValue("RowId", S["Row ID"], DataFieldType.Text, group);
        AddValue("ChoiceId", S["Choice ID"], DataFieldType.Text, group);
        AddValue("ChoiceValue", S["Choice value"], DataFieldType.Text, group);
        AddValue("ChoiceText", S["Choice text"], DataFieldType.Text, group);
        AddValue("NumberValue", S["Number"], DataFieldType.Decimal, group);
        // A date or time answer is the wall-clock value the respondent typed, not a moment in UTC: it is text (as an input
        // holds it: "2026-03-05", "09:00" or "2026-03-05T09:00"), so a report never shifts it to the viewer's time zone.
        AddValue("DateValue", S["Date"], DataFieldType.Text, group);
        AddValue("TextValue", S["Text"], DataFieldType.Text, group);
        AddValue("Score", S["Score"], DataFieldType.Decimal, group);
        AddValue("MaxPoints", S["Max points"], DataFieldType.Decimal, group);
        AddValue("CompletedUtc", S["Completed"], DataFieldType.DateTime, group);
        CompleteDescription();
    }

    protected override IEnumerable<Dictionary<string, object>> Expand(SurveyResponse response, SurveyDefinition definition)
    {
        if (definition is null)
        {
            yield break;
        }

        var questions = SurveyDefinitionQuestions.ById(definition);

        foreach (var row in SurveyAnswerIndexRows.Build(response, definition, _registry))
        {
            var question = questions.GetValueOrDefault(row.QuestionId ?? string.Empty);

            // Carried-forward choices are those of the question they come from.
            var choice = row.ChoiceId is null ? null : SurveyChoiceSource.GetChoices(question, definition).FirstOrDefault(candidate => candidate?.Id == row.ChoiceId);

            yield return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["ResponseId"] = row.ResponseId,
                ["SurveyId"] = row.SurveyId,
                ["VersionNumber"] = (long)row.VersionNumber,
                ["QuestionId"] = row.QuestionId,
                ["QuestionName"] = row.QuestionName,
                ["RowId"] = row.RowId,
                ["ChoiceId"] = row.ChoiceId,
                ["ChoiceValue"] = choice?.Value,
                ["ChoiceText"] = choice?.Text,
                ["NumberValue"] = row.NumberValue,
                ["DateValue"] = DateText(question, row.DateValue),
                ["TextValue"] = row.TextValue,
                ["Score"] = row.Score,
                ["MaxPoints"] = row.MaxPoints,
                ["CompletedUtc"] = TimeOf(response.SurveyId, row.CompletedUtc),
            };
        }
    }

    // The answer as its question type writes the value (a Date question: the part its mode asks for, as an input holds
    // it); the whole value, without a time zone, when the type is turned off.
    private string DateText(SurveyQuestion question, DateTime? value)
    {
        if (value is not { } date)
        {
            return null;
        }

        var handler = question is null ? null : _registry.GetHandler(question.ControlType);
        var text = handler?.FormatAnswer(question, new SurveyAnswer { Date = date }, new SurveyFormatContext { UseValues = true });

        return string.IsNullOrEmpty(text) ? date.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) : text;
    }
}
