using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Runtime;

/// <summary>
/// Whether a submitted response can be opened again at all, whatever the time is.
/// </summary>
internal static class SurveyReopening
{
    /// <summary>
    /// Gets why a response stays submitted.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="version">The version the response was given on.</param>
    /// <param name="response">The response.</param>
    /// <returns>The reason, or <see langword="null"/> when its respondent may change it.</returns>
    public static SurveyErrorCode? Refuse(Survey survey, SurveyVersion version, SurveyResponse response)
    {
        if (response.Status != SurveyResponseStatus.Completed
            || version.Definition.Navigation?.AllowEditAfterSubmit != true
            || !SurveyResponseTransitions.Table.CanMove(response.Status, SurveyResponseStatus.InProgress)
            || survey.Status != SurveyStatus.Open && !response.IsTest)
        {
            return SurveyErrorCode.InvalidState;
        }

        return string.IsNullOrEmpty(response.ImportedFrom) ? null : SurveyErrorCode.Imported;
    }
}
