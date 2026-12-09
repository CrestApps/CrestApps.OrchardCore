using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Removes an accommodation of a survey and records who removed it, as the Accommodations page's Revoke action does.
/// </summary>
public sealed class RevokeSurveyAccommodationTool : SurveyDistributionToolBase
{
    private const string Refused = "Nothing was revoked";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "accommodationId": { "type": "string", "description": "The accommodation's id (from listSurveyAccommodations)." }
          },
          "required": ["survey", "accommodationId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.RevokeSurveyAccommodation;

    /// <inheritdoc />
    public override string Description => "Removes an accommodation (extra time, extra attempts or another window) from a survey or quiz whose accommodations the user manages. The person or audience loses it from their next attempt.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.ManageOverrides, Refused, cancellationToken);

        if (survey is null)
        {
            return error;
        }

        var accommodationId = Read(arguments, "accommodationId");

        if (accommodationId is null)
        {
            return $"{Refused}: say which accommodation, by its id (find it with {SurveysAIConstants.Tools.ListSurveyAccommodations}).";
        }

        var revoked = await services.GetRequiredService<SurveyOverrideEditor>().RevokeAsync(user, survey, accommodationId, cancellationToken);

        if (revoked is null)
        {
            return $"{Refused}: the survey '{survey.Name}' has no accommodation '{accommodationId}'. Find it with {SurveysAIConstants.Tools.ListSurveyAccommodations}.";
        }

        return Json(new
        {
            message = "The accommodation was revoked.",
            id = revoked.ItemId,
            survey = survey.Name,
            reason = revoked.Reason,
        });
    }
}
