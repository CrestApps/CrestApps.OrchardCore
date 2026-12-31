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
/// Checks that the caller may change the survey a call names, as its designer does: with the permission for every survey,
/// the one for their own, or the access another module grants, such as the one of the staff of a course.
/// </summary>
internal sealed class ManageSurveyPolicy : AIToolRecordPolicy<Survey>
{
    private readonly ISurveyAuthorizationService _surveyAuthorizationService;
    private readonly SurveyResultsReader _surveys;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManageSurveyPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="surveyAuthorizationService">The survey authorization service.</param>
    /// <param name="surveys">The reader that finds the survey for the tool.</param>
    public ManageSurveyPolicy(
        IAuthorizationService authorizationService,
        ISurveyAuthorizationService surveyAuthorizationService,
        SurveyResultsReader surveys)
        : base(authorizationService)
    {
        _surveyAuthorizationService = surveyAuthorizationService;
        _surveys = surveys;
    }

    /// <inheritdoc/>
    public override Permission Permission => SurveysPermissions.ManageSurveys;

    /// <summary>
    /// Determines whether a user may pick the tool: they may change their own surveys, as everyone who may change all of
    /// them does.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return AuthorizationService.AuthorizeAsync(user, SurveysPermissions.ManageOwnSurveys);
    }

    /// <inheritdoc/>
    protected override async ValueTask<Survey> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return await _surveys.FindAsync(ReadSurvey(context), cancellationToken);
    }

    /// <inheritdoc/>
    protected override Task<bool> IsAuthorizedAsync(AIToolAccessContext context, Survey record)
    {
        return _surveyAuthorizationService.AuthorizeAsync(context.User, record, SurveyOperation.Manage);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return ReadSurvey(context) is { } survey
            ? $"The current user may not change a survey with the name or ID '{survey}'. Check the name with them: create_survey_draft gives the name of a survey it drafts."
            : "The survey argument is required. Pass the name create_survey_draft gave.";
    }

    private static string ReadSurvey(AIToolAccessContext context)
    {
        return SurveysAIToolBase.Read(context.Arguments, "survey");
    }
}
