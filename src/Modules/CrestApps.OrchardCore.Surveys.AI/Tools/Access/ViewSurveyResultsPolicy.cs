using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Surveys.AI.Tools.Access;

/// <summary>
/// Checks that the caller may view the responses of the survey a call names, as its results page does: with the permission
/// for every survey, the one for their own, or the access another module grants, such as the one of the staff of a course.
/// </summary>
internal sealed class ViewSurveyResultsPolicy : AIToolRecordPolicy<Survey>
{
    private readonly ISurveyAuthorizationService _surveyAuthorizationService;
    private readonly SurveyResultsReader _resultsReader;

    /// <summary>
    /// Initializes a new instance of the <see cref="ViewSurveyResultsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="surveyAuthorizationService">The survey authorization service.</param>
    /// <param name="resultsReader">The reader that finds the survey for the tool.</param>
    public ViewSurveyResultsPolicy(
        IAuthorizationService authorizationService,
        ISurveyAuthorizationService surveyAuthorizationService,
        SurveyResultsReader resultsReader)
        : base(authorizationService)
    {
        _surveyAuthorizationService = surveyAuthorizationService;
        _resultsReader = resultsReader;
    }

    /// <inheritdoc/>
    public override Permission Permission => SurveysPermissions.ViewSurveyResponses;

    /// <summary>
    /// Determines whether a user may pick the tool: they may view the responses of their own surveys, as everyone who may
    /// view all of them does.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return AuthorizationService.AuthorizeAsync(user, SurveysPermissions.ViewOwnSurveyResponses);
    }

    /// <inheritdoc/>
    protected override async ValueTask<Survey> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return await _resultsReader.FindAsync(ReadSurvey(context), cancellationToken);
    }

    /// <inheritdoc/>
    protected override Task<bool> IsAuthorizedAsync(AIToolAccessContext context, Survey record)
    {
        return _surveyAuthorizationService.AuthorizeAsync(context.User, record, SurveyOperation.ViewResponses);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return ReadSurvey(context) is { } survey
            ? $"The current user may not read the results of a survey with the name or ID '{survey}'. Check the name with them, or use list_surveys to find the right one."
            : "The survey argument is required. Use list_surveys to find it.";
    }

    private static string ReadSurvey(AIToolAccessContext context)
    {
        return SurveysAIToolBase.Read(context.Arguments, "survey");
    }
}
