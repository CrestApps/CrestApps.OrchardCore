using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Deletes a survey that has no responses, as the survey list's Delete action does. A survey with responses is archived
/// instead, and a survey another item owns (a course quiz, say) goes with that item.
/// </summary>
public sealed class DeleteSurveyTool : SurveysAIToolBase
{
    private const string Refused = "Nothing was deleted";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." }
          },
          "required": ["survey"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.DeleteSurvey;

    /// <inheritdoc />
    public override string Description => "Deletes a survey that has no responses, with its versions and collectors, for good. A survey with responses can't be deleted (archive it with setSurveyStatus), and one that belongs to another item, such as a course quiz, is deleted with that item.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Manage, Refused, cancellationToken);

        if (survey is null)
        {
            return error;
        }

        // A survey another feature owns goes with its owner; deleting it here would leave the owner pointing at a survey
        // that no longer exists.
        if (survey.Owner is not null)
        {
            return $"{Refused}: '{survey.Name}' belongs to another item and is deleted with it. Delete or change that item instead.";
        }

        var result = await services.GetRequiredService<ISurveyManager>().DeleteSurveyAsync(survey.ItemId, cancellationToken);

        if (result == SurveyErrorCode.HasResponses)
        {
            return $"{Refused}: '{survey.Name}' has responses and can't be deleted. Archive it instead with {SurveysAIConstants.Tools.SetSurveyStatus}.";
        }

        if (result != SurveyErrorCode.None)
        {
            return $"{Refused}: '{survey.Name}' could not be deleted ({result}).";
        }

        return Json(new
        {
            message = $"The survey '{survey.Name}' has been deleted.",
        });
    }
}
