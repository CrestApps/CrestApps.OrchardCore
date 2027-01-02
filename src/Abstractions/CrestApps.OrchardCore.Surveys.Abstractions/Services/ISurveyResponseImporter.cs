namespace CrestApps.OrchardCore.Surveys.Services;

/// <summary>
/// Writes past responses as they were: with their times, answers and score, from a recipe or from another system. No rule
/// of the survey is applied, nothing is scored and nobody is told. Start a response through
/// <see cref="ISurveyResponseService"/> instead when somebody responds now.
/// </summary>
/// <remarks>
/// A response whose <see cref="Models.SurveyResponse.ImportedFrom"/> is set keeps the score it came with: it is never
/// scored again or reopened. Staff can still set its total with a reason. The anonymity of the survey wins over what the
/// response says: an anonymous response loses who gave it and its number, and one that came from another system also
/// keeps only the day of its times.
/// </remarks>
public interface ISurveyResponseImporter
{
    /// <summary>
    /// Writes a response in the current session.
    /// </summary>
    /// <param name="import">The response.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The stored response, and whether it is new.</returns>
    Task<SurveyResponseImportResult> ImportAsync(SurveyResponseImport import, CancellationToken cancellationToken = default);
}
