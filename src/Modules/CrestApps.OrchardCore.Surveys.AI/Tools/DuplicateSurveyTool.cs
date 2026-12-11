using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Copies a survey as a new draft, as the survey list's Copy action does: the draft's pages and questions, its details,
/// access settings and retention. It needs the right to manage the survey and to create surveys. A technical name given
/// is checked as the Create page checks it; without one the copy is named after the survey.
/// </summary>
public sealed class DuplicateSurveyTool : SurveysAIToolBase
{
    private const string Refused = "Nothing was copied";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "name": { "type": "string", "description": "Optional. The copy's technical name: lowercase letters, digits and dashes, not used by another survey. By default the survey's name with '-copy'." }
          },
          "required": ["survey"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.DuplicateSurvey;

    /// <inheritdoc />
    public override string Description => "Copies a survey as a new draft under a new technical name, with its pages, questions, details, access settings and retention, but no responses, versions or collectors. The copy is not published.";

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

        // A copy is a new survey: the page also needs the right to create surveys.
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, SurveysPermissions.ManageOwnSurveys))
        {
            return $"{Refused}: the user isn't allowed to create surveys.";
        }

        // The name is checked as the new survey page checks it.
        var name = Read(arguments, "name");

        switch (await services.GetRequiredService<SurveyTemplateCatalog>().CheckNameAsync(name, cancellationToken))
        {
            case SurveyNameProblem.Invalid:
                return $"{Refused}: the technical name may hold only lowercase letters, digits and dashes.";
            case SurveyNameProblem.Taken:
                return $"{Refused}: another survey uses the technical name '{name}'.";
        }

        var copy = await services.GetRequiredService<ISurveyManager>().DuplicateAsync(survey.ItemId, name, cancellationToken);

        if (copy is null)
        {
            return $"{Refused}: the survey '{survey.Name}' could not be found.";
        }

        return Json(new
        {
            message = $"'{survey.Name}' has been copied as the draft '{copy.Name}'. It is not published.",
            id = copy.ItemId,
            name = copy.Name,
            title = copy.Title,
            designer = AdminPath(services, $"surveys/{copy.ItemId}/design"),
        });
    }
}
