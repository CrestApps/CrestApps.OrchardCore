using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Surveys.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.RateLimits;

namespace CrestApps.OrchardCore.Surveys.Controllers;

/// <summary>
/// The answers of a completed response as someone other than its respondent reads them, when an
/// <see cref="ISurveyResponseReader"/> lets them. It shows the answers only: never a score, feedback or correct answers,
/// and never a response to an anonymous survey.
/// </summary>
[Authorize]
public sealed class SharedSurveyResponseController : Controller
{
    private readonly SurveyResponseStore _responseStore;
    private readonly SurveyStore _surveyStore;
    private readonly SurveyRuntimeVersions _versions;
    private readonly SurveyRunnerShapes _shapes;
    private readonly IEnumerable<ISurveyResponseReader> _readers;

    /// <summary>
    /// Initializes a new instance of the <see cref="SharedSurveyResponseController"/> class.
    /// </summary>
    /// <param name="responseStore">The response store.</param>
    /// <param name="surveyStore">The survey store.</param>
    /// <param name="versions">The runtime versions.</param>
    /// <param name="shapes">The runner shapes.</param>
    /// <param name="readers">The rules that let others read a response.</param>
    public SharedSurveyResponseController(
        SurveyResponseStore responseStore,
        SurveyStore surveyStore,
        SurveyRuntimeVersions versions,
        SurveyRunnerShapes shapes,
        IEnumerable<ISurveyResponseReader> readers)
    {
        _responseStore = responseStore;
        _surveyStore = surveyStore;
        _versions = versions;
        _shapes = shapes;
        _readers = readers;
    }

    /// <summary>
    /// Shows the answers of a response to a person who may read them. Anyone else gets the same answer as for a response
    /// that does not exist.
    /// </summary>
    /// <param name="responseId">The response.</param>
    /// <returns>The answers.</returns>
    [HttpGet("s/r/{responseId}/answers")]
    [RateLimitGroup(RespondRateLimitsStartup.ResponseRateLimitGroup, RespondRateLimitsStartup.ClientCeilingGroup)]
    public async Task<IActionResult> Answers(string responseId)
    {
        if (string.IsNullOrEmpty(responseId) || responseId.Length > 64)
        {
            return NotFound();
        }

        var response = await _responseStore.FindByIdAsync(responseId, HttpContext.RequestAborted);
        var survey = response is null ? null : await _surveyStore.FindByIdAsync(response.SurveyId, HttpContext.RequestAborted);

        if (survey is null
            || response.Status != SurveyResponseStatus.Completed
            || response.IsTest
            || SurveyAnonymity.IsAnonymous(survey)
            || await ReadAsync(survey, response) is not { } reading
            || await _versions.GetAsync(survey, response) is not { Definition: not null } version)
        {
            return NotFound();
        }

        return View("~/Areas/CrestApps.OrchardCore.Surveys/Views/SurveyRunner/Review.cshtml", new SurveyReviewViewModel
        {
            Survey = survey,
            Title = string.IsNullOrWhiteSpace(version.Definition.Title) ? survey.Title : version.Definition.Title,
            Response = response,
            Reading = reading,
            Shows = ReviewShows.Responses,
            Questions = await _shapes.BuildReviewAsync(survey, version, response, ReviewShows.Responses, forRespondent: true),
        });
    }

    private async Task<SurveyResponseReading> ReadAsync(Survey survey, SurveyResponse response)
    {
        foreach (var reader in _readers)
        {
            if (await reader.ReadAsync(User, survey, response, HttpContext.RequestAborted) is { } reading)
            {
                return reading;
            }
        }

        return null;
    }
}
