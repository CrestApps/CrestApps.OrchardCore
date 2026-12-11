using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Throws away the unpublished changes of a survey's draft by copying the published version over it, as the designer's
/// Discard button does. A survey that was never published has no version to go back to.
/// </summary>
public sealed class DiscardSurveyDraftTool : SurveysAIToolBase
{
    private const string Refused = "Nothing was discarded";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "draftVersion": { "type": "integer", "description": "Optional. The draftVersion editSurveyDraft's show returned; the discard is refused when someone changed the draft since." }
          },
          "required": ["survey"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.DiscardSurveyDraft;

    /// <inheritdoc />
    public override string Description => "Throws away the unpublished changes of a survey's draft: the draft becomes the published version again. It can't be undone. A survey that was never published can't be discarded.";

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

        if (string.IsNullOrEmpty(survey.PublishedVersionId))
        {
            return $"{Refused}: '{survey.Name}' has never been published, so there is no version to go back to.";
        }

        if (!survey.HasUnpublishedChanges)
        {
            return $"{Refused}: the draft of '{survey.Name}' has no unpublished changes.";
        }

        var expected = survey.DraftModifiedUtc;

        if (Read(arguments, "draftVersion") is { } version)
        {
            if (!long.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) || SurveyDraftStamp.ToUtc(ticks) is not { } stamp)
            {
                return $"{Refused}: draftVersion must be the number editSurveyDraft's show returned.";
            }

            expected = stamp;
        }

        var result = await services.GetRequiredService<ISurveyPublisher>().RestoreAsync(survey.ItemId, survey.PublishedVersionId, expected, cancellationToken);

        if (result == SurveyErrorCode.Busy)
        {
            return $"{Refused}: someone else changed the draft since it was read. Read it again and ask the user again.";
        }

        if (result != SurveyErrorCode.None)
        {
            // Nothing was replaced (the published version can't be found), so the draft keeps its unpublished changes.
            return $"{Refused}: the published version could not be found, so the draft was not replaced.";
        }

        return Json(new
        {
            message = $"The draft of '{survey.Name}' has been replaced with the published version {survey.PublishedVersionNumber}.",
            survey = survey.Name,
        });
    }
}
