using System.Security.Claims;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.Core.Scoring;

/// <summary>
/// The rules every grading path of a response follows on top of being allowed to grade its survey
/// (<see cref="ISurveyGradingQueue.CanGradeAsync"/>): the Grade page, a score change, a regrade, regrading versions and
/// the AI tools all ask it, so they can't drift apart.
/// </summary>
public sealed class SurveyGradingRules
{
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyGradingRules"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services, for the small-group rule, the score change checks, the authorization
    /// services, the response queries and the version store, resolved when used.</param>
    public SurveyGradingRules(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Decides whether a user may open a response for grading: nobody grades, rescores or regrades their own work, and a
    /// real response of an anonymous survey opens under the shared small-group rule (as Details does): its status group
    /// and its joint key (collector, version, context kind) must both be large enough, so a grader can't read the first
    /// answers one at a time before there is a crowd to hide in, nor the answers of the one person a link was sent to.
    /// The refusal doesn't say which group is small.
    /// </summary>
    /// <param name="user">The grader.</param>
    /// <param name="survey">The survey, or <see langword="null"/> when it no longer exists.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see cref="SurveyGradingRefusal.None"/>.</returns>
    public async Task<SurveyGradingRefusal> RefuseAsync(ClaimsPrincipal user, Survey survey, SurveyResponse response, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(response);

        if (SurveyOwnWork.IsOwn(user, response))
        {
            return SurveyGradingRefusal.OwnResponse;
        }

        if (survey is null || !SurveyAnonymity.IsAnonymous(survey) || response.IsTest)
        {
            return SurveyGradingRefusal.None;
        }

        return await _serviceProvider.GetRequiredService<SurveyAnonymousGroups>().ShowsAsync(survey, response, cancellationToken)
            ? SurveyGradingRefusal.None
            : SurveyGradingRefusal.HiddenGroup;
    }

    /// <summary>
    /// Gets the minimum group size of a survey, for the notice of a <see cref="SurveyGradingRefusal.HiddenGroup"/> refusal.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <returns>The minimum.</returns>
    public Task<int> MinimumGroupSizeAsync(Survey survey)
        => _serviceProvider.GetRequiredService<SurveyAnonymousGroups>().MinimumGroupSizeAsync(survey);

    /// <summary>
    /// Gets whether a user may change given scores (the total, a regrade, grades of a graded response, another version's
    /// key): every registered score change check must allow it on top of the grading permission, such as Override grades
    /// on a course quiz.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="response">The response, or <see langword="null"/> for many responses at once.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    public Task<bool> CanChangeScoresAsync(ClaimsPrincipal user, Survey survey, SurveyResponse response, CancellationToken cancellationToken = default)
        => _serviceProvider.GetRequiredService<SurveyScoreChangeChecks>().AllowAsync(user, survey, response, cancellationToken);

    /// <summary>
    /// Gets whether a user may grade a survey as a whole, as Regrade versions requires: the Grade survey responses
    /// permission, or the right to grade that survey.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    public async Task<bool> CanGradeSurveyAsync(ClaimsPrincipal user, Survey survey, CancellationToken cancellationToken = default)
    {
        if (await _serviceProvider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, SurveysPermissions.GradeSurveyResponses))
        {
            return true;
        }

        return _serviceProvider.GetService<ISurveyAuthorizationService>() is { } surveyAuthorization
            && await surveyAuthorization.AuthorizeAsync(user, survey, SurveyOperation.Grade, cancellationToken);
    }

    /// <summary>
    /// Gets whether a user has a response in one of the given versions of a survey: nobody regrades their own work, so a
    /// grader who answered one of these versions leaves the regrade to someone else.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="versionIds">The versions.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they have.</returns>
    public async Task<bool> HasOwnResponseAsync(ClaimsPrincipal user, Survey survey, IReadOnlyCollection<string> versionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);

        var userId = SurveyOwnWork.UserIdOf(user);

        if (string.IsNullOrEmpty(userId) || versionIds is not { Count: > 0 })
        {
            return false;
        }

        var queries = _serviceProvider.GetRequiredService<ISurveyResponseQueries>();

        foreach (var version in await _serviceProvider.GetRequiredService<SurveyVersionStore>().ListRowsAsync(survey.ItemId, cancellationToken))
        {
            if (!versionIds.Contains(version.ItemId, StringComparer.Ordinal))
            {
                continue;
            }

            var (count, _) = await queries.ListAsync(new SurveyResponseQuery
            {
                SurveyIds = [survey.ItemId],
                UserId = userId,
                VersionNumber = version.Number,
                Take = 1,
            }, cancellationToken);

            if (count > 0)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Why a response can't be graded by a user who may grade its survey.
/// </summary>
public enum SurveyGradingRefusal
{
    /// <summary>
    /// It can be graded.
    /// </summary>
    None,

    /// <summary>
    /// It is the user's own response: someone else must grade it.
    /// </summary>
    OwnResponse,

    /// <summary>
    /// It is a response of an anonymous survey that too few responses are like: it is hidden so no one can be recognized.
    /// </summary>
    HiddenGroup,
}
