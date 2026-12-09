using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Publishes a survey's draft as a new version with notes, as the Publish page does. It needs the token
/// <see cref="PreviewSurveyPublishTool"/> returned for the draft as it is now, and <c>confirmDestructive</c> exactly when
/// the page asks for it: changes that affect answers already given to a survey that has a published version.
/// </summary>
public sealed class PublishSurveyTool : SurveysAIToolBase
{
    private const string Refused = "Nothing was published";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "previewToken": { "type": "string", "description": "The previewToken previewSurveyPublish returned for this survey." },
            "notes": { "type": "string", "description": "Optional. What changed in this version, for the version list." },
            "confirmDestructive": { "type": "boolean", "description": "Required true when the preview said confirmDestructive: the user agreed to changes that affect answers already given." }
          },
          "required": ["survey", "previewToken"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.PublishSurvey;

    /// <inheritdoc />
    public override string Description => "Publishes a survey's draft as a new version with optional notes. Needs the previewToken of previewSurveyPublish for the draft as it is now, and confirmDestructive true when the preview asked for it. Call it only after the user saw the preview and agreed.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Publish, Refused, cancellationToken);

        if (survey is null)
        {
            return error;
        }

        survey.Draft ??= new SurveyDefinition();

        var publisher = services.GetRequiredService<ISurveyPublisher>();
        var preview = await publisher.PreviewAsync(survey, cancellationToken);

        // Refusals that the preview already shows come first, so they don't use up the token.
        if (!preview.CanPublish)
        {
            return $"{Refused}: the draft has problems to fix first: {string.Join(" ", preview.Messages.Where(message => message.IsError).Select(message => message.Message))}";
        }

        if (preview.Diff.HasDestructiveChanges && !string.IsNullOrEmpty(survey.PublishedVersionId) && ReadBool(arguments, "confirmDestructive") != true)
        {
            return $"{Refused}: some changes affect answers already given. Show them to the user (from {SurveysAIConstants.Tools.PreviewSurveyPublish}) and publish with confirmDestructive true only once they agree.";
        }

        if (await SurveyPublishTokens.TakeAsync(services, user, survey, Read(arguments, "previewToken"), Refused, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var result = await publisher.PublishAsync(survey.ItemId, Read(arguments, "notes"), SurveyUserIds.Of(user), cancellationToken);

        if (!result.Succeeded)
        {
            var problems = result.Messages.Where(message => message.IsError).Select(message => message.Message).ToList();

            return problems.Count > 0
                ? $"{Refused}: the draft has problems to fix first: {string.Join(" ", problems)}"
                : $"{Refused}: the survey could not be published ({result.Error}). Try again on its Publish page.";
        }

        return Json(new
        {
            message = $"Version {result.Version.Number} of '{survey.Name}' has been published.",
            version = result.Version.Number,
            publishedAt = await LocalTimeAsync(services, result.Version.PublishedUtc),
            collectors = AdminPath(services, $"surveys/{survey.ItemId}/collectors"),
        });
    }
}
