using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Services;

/// <summary>
/// What <see cref="ISurveyResponseImporter"/> wrote.
/// </summary>
/// <param name="Response">The stored response.</param>
/// <param name="Created">Whether it is a new one.</param>
public sealed record SurveyResponseImportResult(SurveyResponse Response, bool Created);
