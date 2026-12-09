using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Copies an old version of a survey over its draft, as the Restore action of the survey's Versions page does: Manage
/// and Publish on the survey, the draft must still be the one the assistant read (its draft stamp), and the restore is
/// recorded in the audit trail. The unpublished changes of the draft are lost, so the tool asks for approval.
/// </summary>
public sealed class RestoreSurveyVersionTool : SurveysAIToolBase
{
    private const string Refused = "Nothing was restored";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name (from listSurveys) or id." },
            "version": { "type": "string", "description": "The version to copy over the draft, by number (from listSurveyVersions) or id." },
            "draftStamp": { "type": "string", "description": "The draftStamp listSurveyVersions or compareSurveyVersions gave. A draft changed since is not replaced." }
          },
          "required": ["survey", "version", "draftStamp"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.RestoreSurveyVersion;

    /// <inheritdoc />
    public override string Description => "Copies an old published version of a survey over its draft, as the Versions page's Restore does. The draft's unpublished changes are replaced; nothing is published until the user publishes the draft. Needs the draftStamp from listSurveyVersions or compareSurveyVersions: a draft someone changed since is not replaced. Compare the version with the draft first and tell the user what will be lost.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // Restoring replaces the draft, which is editing: it needs Manage (as the Versions list does) as well as Publish,
        // as the page's Restore does.
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Manage, Refused, cancellationToken);

        if (error is not null)
        {
            return error;
        }

        if (!await services.GetRequiredService<ISurveyAuthorizationService>().AuthorizeAsync(user, survey, SurveyOperation.Publish, cancellationToken))
        {
            return $"{Refused}: the user isn't allowed to publish the survey '{survey.Name}'.";
        }

        var history = services.GetRequiredService<SurveyVersionHistory>();
        var reference = Read(arguments, "version");
        var version = await history.FindAsync(survey.ItemId, reference, cancellationToken);

        if (version is null)
        {
            return reference is null
                ? $"{Refused}: say which version, by number. Find them with {SurveysAIConstants.Tools.ListSurveyVersions}."
                : $"{Refused}: the survey '{survey.Name}' has no version '{reference}'. Find its versions with {SurveysAIConstants.Tools.ListSurveyVersions}.";
        }

        DateTime? expected = null;

        if (SurveyDraftStampText.TryRead(Read(arguments, "draftStamp"), out var stamp))
        {
            expected = stamp;
        }
        else if (survey.DraftModifiedUtc is not null)
        {
            return $"{Refused}: give the draftStamp {SurveysAIConstants.Tools.ListSurveyVersions} returned, so a draft changed since is not replaced.";
        }

        var result = await history.RestoreAsync(survey, version.ItemId, expected, SurveyUserIds.Of(user), cancellationToken);

        // The publisher saves the draft on the survey it loads, so the stamp given back is read again.
        var restored = result == SurveyErrorCode.None ? await FindSurveyAsync(services, survey.ItemId, cancellationToken) ?? survey : survey;

        return result switch
        {
            SurveyErrorCode.None => Json(new
            {
                survey = survey.Name,
                restored = version.Number,
                draftStamp = SurveyDraftStampText.From(restored.DraftModifiedUtc),
                designer = AdminPath(services, $"surveys/{survey.ItemId}/design"),
                message = $"Version {version.Number} was copied into the draft. Publish the draft to use it.",
            }),
            SurveyErrorCode.Busy => $"{Refused}: someone changed the draft since it was read. Read the versions again with {SurveysAIConstants.Tools.ListSurveyVersions} and try again.",
            _ => $"{Refused}: the version could not be restored.",
        };
    }
}
