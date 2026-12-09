using System.Globalization;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// The base of the AI tools of survey responses and grading: on top of <see cref="SurveysAIToolBase"/>, it finds a
/// response with its survey, writes a time as the responses pages show it (by the day only on an anonymous survey), and
/// writes an answer as plain, cleaned text.
/// </summary>
public abstract class SurveyResponsesToolBase : SurveysAIToolBase
{
    /// <summary>
    /// Finds a response by its id, with its survey.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="responseId">The response id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The response and its survey; both <see langword="null"/> when there is none.</returns>
    protected static async Task<(SurveyResponse Response, Survey Survey)> FindResponseAsync(IServiceProvider services, string responseId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(responseId))
        {
            return (null, null);
        }

        var response = await services.GetRequiredService<SurveyResponseStore>().FindByIdAsync(responseId.Trim(), cancellationToken);
        var survey = response is null ? null : await services.GetRequiredService<SurveyStore>().FindByIdAsync(response.SurveyId, cancellationToken);

        return survey is null ? (null, null) : (response, survey);
    }

    /// <summary>
    /// Writes a time of a response as the responses pages show it: on an anonymous survey the day only, in the site's
    /// time zone, so a time can't be lined up with one recorded elsewhere; otherwise the time in the caller's or the
    /// site's time zone, never in UTC.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="utc">The UTC time, or <see langword="null"/>.</param>
    /// <param name="anonymous">Whether the survey is anonymous.</param>
    /// <returns>The time or day, or <see langword="null"/>.</returns>
    protected static async Task<string> ShownTimeAsync(IServiceProvider services, DateTime? utc, bool anonymous)
    {
        if (utc is null || utc.Value == default)
        {
            return null;
        }

        if (!anonymous)
        {
            return await LocalTimeAsync(services, utc);
        }

        var day = services.GetService<SurveyAnonymousDays>() is { } days ? await days.DayAsync(utc) : null;

        return day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Writes how long a response took as the responses pages show it: in whole minutes on an anonymous survey.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="anonymous">Whether the survey is anonymous.</param>
    /// <returns>The minutes, or <see langword="null"/> when the response isn't finished.</returns>
    protected static decimal? ShownMinutes(SurveyResponse response, bool anonymous)
    {
        if (response?.CompletedUtc is not { } completed)
        {
            return null;
        }

        var duration = SurveyAnonymity.ShownDuration(completed - response.StartedUtc, anonymous);

        return Math.Round((decimal)duration.TotalMinutes, anonymous ? 0 : 1, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Writes an answer as plain text, as the grading page shows it, cleaned as untrusted text written by a respondent.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="question">The question.</param>
    /// <param name="answer">The answer, or <see langword="null"/>.</param>
    /// <param name="definition">The definition the response was given on.</param>
    /// <returns>The text, or <see langword="null"/> when there is no answer.</returns>
    protected static string AnswerText(IServiceProvider services, SurveyQuestion question, SurveyAnswer answer, SurveyDefinition definition)
    {
        if (question is null || answer is null)
        {
            return null;
        }

        var handler = services.GetService<ISurveyControlRegistry>()?.GetHandler(question.ControlType);
        var text = handler?.FormatAnswer(question, answer, new SurveyFormatContext { Definition = definition });

        return string.IsNullOrWhiteSpace(text) ? null : SurveyRespondentText.Clean(text);
    }

    /// <summary>
    /// Names a response's status as the responses list does.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <returns>The name.</returns>
    protected static string StatusText(SurveyResponseStatus status)
        => status switch
        {
            SurveyResponseStatus.Completed => "Completed",
            SurveyResponseStatus.ScreenedOut => "Screened out",
            SurveyResponseStatus.Abandoned => "Abandoned",
            SurveyResponseStatus.Voided => "Voided",
            _ => "In progress",
        };

    /// <summary>
    /// Says why a grading change failed, as the grading page says it.
    /// </summary>
    /// <param name="refused">How the sentence starts, such as "Nothing was graded".</param>
    /// <param name="error">The error.</param>
    /// <returns>The sentence.</returns>
    protected static string GradingError(string refused, SurveyErrorCode error)
        => error switch
        {
            SurveyErrorCode.NotFound => $"{refused}: the response or its version could not be found.",
            SurveyErrorCode.InvalidState => $"{refused}: only a completed response of a scored survey can be graded, and only a graded one can have its score changed.",
            SurveyErrorCode.Busy => $"{refused}: someone changed the response meanwhile. Try again.",
            _ => $"{refused}: check the points: each must be between 0 and the most points of its question, every question id must be one of the response's, and a score change needs a reason.",
        };
}
