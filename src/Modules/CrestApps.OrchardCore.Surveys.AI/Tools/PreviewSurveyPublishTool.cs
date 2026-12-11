using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Shows what publishing a survey's draft would do, as the Publish page does: the problems to fix first, and the changes
/// against the published version, each marked when it affects answers already given. When the draft can be published, it
/// returns the token <see cref="PublishSurveyTool"/> needs, bound to the caller and to the draft as previewed.
/// </summary>
public sealed class PreviewSurveyPublishTool : SurveysAIToolBase
{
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
    public override string Name => SurveysAIConstants.Tools.PreviewSurveyPublish;

    /// <inheritdoc />
    public override string Description => "Shows what publishing a survey's draft would do: the problems to fix first, and each change against the published version, marked when it affects answers already given. When it can be published, returns the previewToken publishSurvey needs and says whether confirmDestructive is required. Show the result to the user before publishing.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Publish, "Nothing was previewed", cancellationToken);

        if (survey is null)
        {
            return error;
        }

        survey.Draft ??= new SurveyDefinition();

        var preview = await services.GetRequiredService<ISurveyPublisher>().PreviewAsync(survey, cancellationToken);

        // As the Publish page: changes that affect answers already given need a confirmation once a version is published.
        var confirmDestructive = preview.Diff.HasDestructiveChanges && !string.IsNullOrEmpty(survey.PublishedVersionId);
        string token = null;
        string expiresAt = null;

        if (preview.CanPublish)
        {
            if (await SurveyPublishTokens.IssueAsync(services, user, survey, cancellationToken) is not { } issued)
            {
                return "Nothing was previewed: the site can't keep preview tokens right now. Publish on the survey's Publish page.";
            }

            token = issued.Token;
            expiresAt = await LocalTimeAsync(services, issued.ExpiresUtc);
        }

        return Json(new
        {
            survey = survey.Name,
            canPublish = preview.CanPublish,
            newVersion = survey.PublishedVersionNumber + 1,
            hasUnpublishedChanges = survey.HasUnpublishedChanges,
            problems = preview.Messages.Select(message => new { error = message.IsError, message = message.Message }),
            changes = preview.Diff.Changes.Select(change => new
            {
                kind = change.Kind.ToString(),
                target = change.Target,
                name = change.Name,
                detail = change.Detail,
                affectsExistingAnswers = change.Destructive,
            }),
            confirmDestructive,
            previewToken = token,
            expiresAt,
            note = preview.CanPublish
                ? confirmDestructive
                    ? "Some changes affect answers already given. Publish only after the user agreed to them, with confirmDestructive true."
                    : "Publish with this previewToken once the user agreed."
                : "Fix the problems marked as errors in the draft first, then preview again.",
        });
    }
}
