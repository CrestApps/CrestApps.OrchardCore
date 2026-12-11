using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Says what changed between two published versions of a survey, or between a version and the draft, as the survey's
/// Compare page does (<see cref="ISurveyDefinitionDiffer"/>). Needs Manage on the survey.
/// </summary>
public sealed class CompareSurveyVersionsTool : SurveysAIToolBase
{
    /// <summary>
    /// The most changes given back.
    /// </summary>
    public const int MaxChanges = 200;

    private const string Draft = "draft";
    private const string Refused = "Nothing was compared";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name (from listSurveys) or id." },
            "from": { "type": "string", "description": "The older version, by number (from listSurveyVersions) or id." },
            "to": { "type": "string", "description": "Optional. The newer version, by number or id, or draft (the default) for the unpublished draft." }
          },
          "required": ["survey", "from"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.CompareSurveyVersions;

    /// <inheritdoc />
    public override string Description => "Says what changed between two published versions of a survey, or between a version and the draft, as its Compare page does: each page, question, choice, row, ending, variable, quota or setting added, removed, moved or changed, and which changes are destructive for responses already collected.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // The Compare page's check: Manage on the survey.
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Manage, Refused, cancellationToken);

        if (error is not null)
        {
            return error;
        }

        var history = services.GetRequiredService<SurveyVersionHistory>();
        var from = Read(arguments, "from");
        var to = Read(arguments, "to") ?? Draft;

        if (from is null)
        {
            return $"{Refused}: say which version to compare from, by number. Find them with {SurveysAIConstants.Tools.ListSurveyVersions}.";
        }

        var older = await history.FindAsync(survey.ItemId, from, cancellationToken);

        if (older is null)
        {
            return $"{Refused}: the survey '{survey.Name}' has no version '{from}'. Find its versions with {SurveysAIConstants.Tools.ListSurveyVersions}.";
        }

        var toDraft = string.Equals(to, Draft, StringComparison.OrdinalIgnoreCase);
        var newer = toDraft ? null : await history.FindAsync(survey.ItemId, to, cancellationToken);

        if (!toDraft && newer is null)
        {
            return $"{Refused}: the survey '{survey.Name}' has no version '{to}'. Give a version number, or draft.";
        }

        var diff = services.GetRequiredService<ISurveyDefinitionDiffer>().Compare(older.Definition, newer?.Definition ?? survey.Draft);

        return Json(new
        {
            survey = survey.Name,
            from = $"version {older.Number}",
            to = newer is null ? Draft : $"version {newer.Number}",
            count = diff.Changes.Count,
            hasDestructiveChanges = diff.HasDestructiveChanges,
            changes = diff.Changes.Take(MaxChanges).Select(change => new
            {
                kind = change.Kind.ToString(),
                target = change.Target,
                name = change.Name,
                detail = change.Detail,
                destructive = change.Destructive ? true : (bool?)null,
            }),
            changesLeftOut = diff.Changes.Count > MaxChanges ? diff.Changes.Count - MaxChanges : (int?)null,
            draftStamp = SurveyDraftStampText.From(survey.DraftModifiedUtc),
        });
    }
}
