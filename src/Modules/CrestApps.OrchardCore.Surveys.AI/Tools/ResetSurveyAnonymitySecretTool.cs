using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Resets the secret that keeps an anonymous survey's respondents apart, when this server can't read it any more (the
/// survey refuses respondents until then), as the access and settings page's Reset button does. A secret that can still
/// be read is kept. Per-person limits start over and invitation links already sent stop working, so invitations must be
/// sent again. The secret is never shown.
/// </summary>
public sealed class ResetSurveyAnonymitySecretTool : SurveysAIToolBase
{
    private const string Refused = "Nothing was reset";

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
    public override string Name => SurveysAIConstants.Tools.ResetSurveyAnonymitySecret;

    /// <inheritdoc />
    public override string Description => "Resets the anonymity secret of a survey whose secret this server can't read any more, so it takes respondents again. Per-person limits start over and invitation links already sent stop working, so the invitations must be sent again. A readable secret is kept. The secret is never shown.";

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

        if (!await services.GetRequiredService<SurveyAnonymitySecretReset>().ResetAsync(survey, SurveyUserIds.Of(user), cancellationToken))
        {
            return $"{Refused}: the anonymity secret of '{survey.Name}' can be read, so it was kept.";
        }

        return Json(new
        {
            message = $"The anonymity secret of '{survey.Name}' was reset. Per-person limits start over, and invitation links sent before no longer work: send the invitations again.",
        });
    }
}
