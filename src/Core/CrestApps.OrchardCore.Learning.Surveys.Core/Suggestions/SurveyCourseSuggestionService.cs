using CrestApps.Core;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Learning.Surveys.Core.Suggestions;

/// <summary>
/// Picks the courses a completed survey response suggests: those of each score category that got enough points, the
/// category with the most points first.
/// </summary>
public sealed class SurveyCourseSuggestionService
{
    /// <summary>
    /// The most courses suggested to one person.
    /// </summary>
    public const int MaxCourses = 6;

    private readonly ISurveyVersionCache _versions;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyCourseSuggestionService"/> class.
    /// </summary>
    /// <param name="versions">The survey versions.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    public SurveyCourseSuggestionService(
        ISurveyVersionCache versions,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor)
    {
        _versions = versions;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// Gets what a survey suggests.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <returns>The suggestions, empty when it suggests nothing.</returns>
    public static SurveyCourseSuggestions Of(Survey survey)
        => survey is not null && survey.TryGet<SurveyCourseSuggestions>(out var suggestions) && suggestions is not null ? suggestions : new SurveyCourseSuggestions();

    /// <summary>
    /// Gets the published courses a response suggests and the current user may see.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="response">The completed response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The courses, or none.</returns>
    public async Task<IReadOnlyList<ContentItem>> SuggestAsync(Survey survey, SurveyResponse response, CancellationToken cancellationToken = default)
    {
        var suggestions = Of(survey).Categories.Where(suggestion => suggestion.CourseIds is { Count: > 0 }).ToArray();

        if (suggestions.Length == 0
            || response is not { Status: SurveyResponseStatus.Completed, CategoryScores.Count: > 0 }
            || await _versions.GetAsync(response.ScoredWithVersionId ?? response.SurveyVersionId, cancellationToken) is not { Definition: { } definition })
        {
            return [];
        }

        var points = (definition.ScoreCategories ?? [])
            .Where(category => response.CategoryScores.ContainsKey(category.Id))
            .GroupBy(category => category.Name ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => response.CategoryScores[group.First().Id], StringComparer.OrdinalIgnoreCase);

        var ids = suggestions
            .Where(suggestion => points.TryGetValue(suggestion.Category ?? string.Empty, out var score) && score >= suggestion.MinimumPoints)
            .OrderByDescending(suggestion => points[suggestion.Category])
            .SelectMany(suggestion => suggestion.CourseIds)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (ids.Length == 0)
        {
            return [];
        }

        var published = (await _contentManager.GetAsync(ids, VersionOptions.Published)).ToDictionary(course => course.ContentItemId, StringComparer.Ordinal);
        var courses = new List<ContentItem>();

        foreach (var id in ids)
        {
            if (published.TryGetValue(id, out var course)
                && await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, CommonPermissions.ViewContent, course))
            {
                courses.Add(course);

                if (courses.Count == MaxCourses)
                {
                    break;
                }
            }
        }

        return courses;
    }
}
