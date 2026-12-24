using System.Security.Claims;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// Lets a user with Grade own survey responses grade the surveys they own from the whole grading queue, not only from
/// each survey's own link. A user with the global Grade permission sees every survey anyway and is left out.
/// </summary>
public sealed class OwnSurveysGradingScope : ISurveyGradingScope
{
    private readonly IAuthorizationService _authorizationService;
    private readonly SurveyIndexReader _surveyIndex;

    /// <summary>
    /// Initializes a new instance of the <see cref="OwnSurveysGradingScope"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="surveyIndex">The survey index reader.</param>
    public OwnSurveysGradingScope(IAuthorizationService authorizationService, SurveyIndexReader surveyIndex)
    {
        _authorizationService = authorizationService;
        _surveyIndex = surveyIndex;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<string>> GetGradableSurveyIdsAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var userId = SurveyUserIds.Of(user);

        if (string.IsNullOrEmpty(userId)
            || await _authorizationService.AuthorizeAsync(user, SurveysPermissions.GradeSurveyResponses)
            || !await _authorizationService.AuthorizeAsync(user, SurveysPermissions.GradeOwnSurveyResponses))
        {
            return [];
        }

        return await _surveyIndex.ListIdsOwnedByAsync(userId, cancellationToken);
    }
}
