using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Runtime;

/// <summary>
/// The responses a signed-in person gave or started, as their My Surveys page lists them: their own, never voided nor
/// test responses, the most recent first, each with the title of the version they answered.
/// </summary>
public sealed class SurveyMyResponses
{
    private readonly SurveyResponseCounter _counter;
    private readonly SurveyStore _surveys;
    private readonly SurveyRuntimeVersions _versions;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyMyResponses"/> class.
    /// </summary>
    /// <param name="counter">Lists the responses of a user.</param>
    /// <param name="surveys">The survey store.</param>
    /// <param name="versions">The versions responses run.</param>
    public SurveyMyResponses(SurveyResponseCounter counter, SurveyStore surveys, SurveyRuntimeVersions versions)
    {
        _counter = counter;
        _surveys = surveys;
        _versions = versions;
    }

    /// <summary>
    /// Lists the responses of a person.
    /// </summary>
    /// <param name="userId">The person's user id; nothing is listed without one.</param>
    /// <param name="take">The most responses listed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The responses with their survey and the title the person saw.</returns>
    public async Task<IReadOnlyList<SurveyMyResponse>> ListAsync(string userId, int take, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        var responses = await _counter.ListForUserAsync(userId, take);
        var surveyIds = responses.Select(response => response.SurveyId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();
        var surveys = surveyIds.Length == 0
            ? new Dictionary<string, Survey>(StringComparer.Ordinal)
            : (await _surveys.GetAsync(surveyIds, cancellationToken)).ToDictionary(survey => survey.ItemId, StringComparer.Ordinal);
        var items = new List<SurveyMyResponse>();

        foreach (var response in responses)
        {
            if (!surveys.TryGetValue(response.SurveyId ?? string.Empty, out var survey))
            {
                continue;
            }

            // The respondent sees the version they answered, never the author's unpublished draft.
            var title = (await _versions.GetAsync(survey, response, cancellationToken))?.Definition?.Title;

            items.Add(new SurveyMyResponse(response, survey, string.IsNullOrWhiteSpace(title) ? survey.Title : title));
        }

        return items;
    }
}

/// <summary>
/// One response of a person.
/// </summary>
/// <param name="Response">The response.</param>
/// <param name="Survey">Its survey.</param>
/// <param name="Title">The title of the version the person answered.</param>
public sealed record SurveyMyResponse(SurveyResponse Response, Survey Survey, string Title);
