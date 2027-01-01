using System.Security.Claims;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Services;

/// <summary>
/// Lets someone other than the respondent read the answers of a completed response on its review page, such as a learner
/// who may see what their manager answered about them. They see the answers only: no score, feedback or correct answers,
/// and nothing of an anonymous survey. Register an implementation with
/// <c>services.AddSurveyResponseReader&lt;TReader&gt;()</c>; without one only the respondent opens the page.
/// </summary>
public interface ISurveyResponseReader
{
    /// <summary>
    /// Gets whether a person may read the answers of a response.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="response">The completed response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    Task<bool> CanReadAsync(ClaimsPrincipal user, Survey survey, SurveyResponse response, CancellationToken cancellationToken = default);
}
