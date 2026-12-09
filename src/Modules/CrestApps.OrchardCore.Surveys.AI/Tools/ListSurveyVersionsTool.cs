using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Results;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Lists a survey's published versions, newest first, as its Versions page does: number, notes, when and by whom each
/// was published (in the user's time zone), and how many responses each has. An anonymous survey's counts follow the
/// small-group rule of the responses list, as <see cref="ListSurveysTool"/> applies it. Needs Manage on the survey.
/// </summary>
public sealed class ListSurveyVersionsTool : SurveysAIToolBase
{
    private const int DefaultTake = 20;
    private const int MaxTake = 50;
    private const string Refused = "Nothing was read";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name (from listSurveys) or id." },
            "skip": { "type": "integer", "minimum": 0, "description": "Optional. How many versions to skip, newest first." },
            "take": { "type": "integer", "minimum": 1, "maximum": 50, "description": "Optional. How many versions to read, 20 by default and at most 50." }
          },
          "required": ["survey"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.ListSurveyVersions;

    /// <inheritdoc />
    public override string Description => "Lists a survey's published versions, newest first, as its Versions page does: number, notes, when and by whom each was published, which one is live, and how many responses each has (none for an anonymous survey's version too few responded to). Also says whether the draft has unpublished changes, with the draftStamp restoreSurveyVersion needs.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // The Versions page's check: Manage on the survey.
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Manage, Refused, cancellationToken);

        if (error is not null)
        {
            return error;
        }

        var skip = Math.Max(0, ReadInt(arguments, "skip") ?? 0);
        var take = Math.Clamp(ReadInt(arguments, "take") ?? DefaultTake, 1, MaxTake);
        var (count, versions) = await services.GetRequiredService<SurveyVersionHistory>().PageAsync(survey.ItemId, skip, take, cancellationToken);
        var anonymous = SurveyAnonymity.IsAnonymous(survey);
        IReadOnlyDictionary<int, long> identifiedCounts = null;

        if (!anonymous && versions.Count > 0)
        {
            // One grouped count of the real responses of every version.
            identifiedCounts = (await services.GetRequiredService<SurveyResultsQueries>().CountByGroupAsync(survey.ItemId, completedOnly: false, cancellationToken))
                .GroupBy(entry => entry.Key.VersionNumber)
                .ToDictionary(group => group.Key, group => group.Sum(entry => entry.Value));
        }

        var shownCounts = anonymous ? services.GetRequiredService<SurveyShownCounts>() : null;
        var rows = new List<object>();

        foreach (var version in versions)
        {
            // An anonymous survey's count follows the responses list's small-group rule, narrowed to the version: none
            // until enough people completed it, and no status too few people share.
            long? responses = anonymous
                ? await shownCounts.CountShownAsync(survey, new SurveyResultsScope { SurveyId = survey.ItemId, VersionNumbers = [version.Number] }, cancellationToken)
                : identifiedCounts.GetValueOrDefault(version.Number);

            rows.Add(new
            {
                number = version.Number,
                id = version.ItemId,
                live = version.Number == survey.PublishedVersionNumber && !string.IsNullOrEmpty(survey.PublishedVersionId) ? true : (bool?)null,
                published = await LocalTimeAsync(services, version.PublishedUtc),
                publishedBy = version.PublishedBy,
                notes = version.Notes,
                responses,
                responsesHidden = responses is null ? "Anonymous survey: too few responses to this version to show a count." : null,
            });
        }

        return Json(new
        {
            survey = survey.Name,
            status = survey.Status.ToString(),
            publishedVersion = survey.PublishedVersionNumber > 0 ? survey.PublishedVersionNumber : (int?)null,
            versions = count,
            draft = new
            {
                unpublishedChanges = survey.HasUnpublishedChanges,
                modified = await LocalTimeAsync(services, survey.DraftModifiedUtc),
                draftStamp = SurveyDraftStampText.From(survey.DraftModifiedUtc),
            },
            items = rows,
            nextSkip = skip + versions.Count < count ? skip + versions.Count : (int?)null,
            page = AdminPath(services, $"surveys/{survey.ItemId}/versions"),
        });
    }
}
