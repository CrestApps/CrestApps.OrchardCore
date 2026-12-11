using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Lists the responses of a survey as its responses page lists them, through the shared <see cref="SurveyResponseList"/>:
/// the same filters, and on an anonymous survey the same small-group rule (nothing until enough responses are completed,
/// no status or group too few responses share), labels instead of response numbers, no names, and days instead of times.
/// </summary>
public sealed class ListSurveyResponsesTool : SurveyResponsesToolBase
{
    private const int MaxResults = 50;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id (find it with listSurveys)." },
            "status": { "type": "string", "enum": ["InProgress", "Completed", "ScreenedOut", "Abandoned", "Voided"], "description": "Optional. Only responses in this status." },
            "version": { "type": "integer", "description": "Optional. Only responses to this published version number." },
            "collector": { "type": "string", "description": "Optional. Only responses given through this collector, by its name or id." },
            "search": { "type": "string", "description": "Optional. A response number on an identified survey, or the whole response label on an anonymous one." },
            "includeTest": { "type": "boolean", "description": "Optional. Also list the test responses staff made while previewing. Default false." },
            "upkeepStopped": { "type": "boolean", "description": "Optional. Only the responses background upkeep stopped trying after too many failures. Default false." },
            "skip": { "type": "integer", "description": "Optional. How many responses to skip, to read the next page. Default 0." },
            "take": { "type": "integer", "description": "Optional. How many responses to return, at most 50. Default 25." }
          },
          "required": ["survey"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.ListSurveyResponses;

    /// <inheritdoc />
    public override string Description => "Lists a survey's responses, newest first: status, dates, duration, score and pass or fail, with the id getSurveyResponse reads. On an anonymous survey respondents are never named, times show as days, and nothing lists until enough responses are completed.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.ViewResponses, "Nothing was listed", cancellationToken);

        if (survey is null)
        {
            return error;
        }

        var collectorId = await FindCollectorIdAsync(services, survey, Read(arguments, "collector"), cancellationToken);

        if (collectorId == string.Empty)
        {
            return $"Nothing was listed: the survey '{survey.Name}' has no collector '{Read(arguments, "collector")}'.";
        }

        var skip = Math.Max(0, ReadInt(arguments, "skip") ?? 0);
        var take = Math.Clamp(ReadInt(arguments, "take") ?? 25, 1, MaxResults);
        var page = await services.GetRequiredService<SurveyResponseList>().ListAsync(survey, new SurveyResponseListFilter
        {
            Status = Read(arguments, "status"),
            Version = ReadInt(arguments, "version")?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            CollectorId = collectorId,
            Search = Read(arguments, "search"),
            IncludeTest = ReadBool(arguments, "includeTest") == true,
            UpkeepStopped = ReadBool(arguments, "upkeepStopped") == true,
        }, skip, take, cancellationToken);

        if (page.HiddenBelow > 0)
        {
            return Json(new
            {
                survey = survey.Name,
                count = (int?)null,
                responses = Array.Empty<object>(),
                note = $"This survey is anonymous: no response is listed until at least {page.HiddenBelow} of the responses these filters select are completed, so no one can be recognized.",
            });
        }

        var names = services.GetRequiredService<SurveyRespondentNames>();
        var attributes = page.IsAnonymous ? await services.GetRequiredService<SurveyAnonymousGroups>().AttributesAsync(survey, cancellationToken) : null;
        var rows = new List<object>();

        foreach (var response in page.Items)
        {
            var shows = attributes?.Of(response) ?? SurveyRowAttributes.All;

            rows.Add(new
            {
                id = response.ItemId,
                label = await names.GetLabelAsync(survey, response, cancellationToken),
                respondent = await names.GetAsync(response, survey, cancellationToken),
                status = StatusText(response.Status),
                test = response.IsTest ? true : (bool?)null,
                needsGrading = response.Status == SurveyResponseStatus.Completed && response.Grading == GradingStatus.Pending ? true : (bool?)null,
                version = shows.ShowsVersion || response.IsTest ? response.VersionNumber : (int?)null,
                started = await ShownTimeAsync(services, response.StartedUtc, page.IsAnonymous && !response.IsTest),
                completed = await ShownTimeAsync(services, response.CompletedUtc, page.IsAnonymous && !response.IsTest),
                minutes = ShownMinutes(response, page.IsAnonymous && !response.IsTest),
                score = response.Score,
                maxScore = response.MaxScore,
                percent = response.Percent,
                passed = response.Passed,
                upkeepStopped = response.UpkeepFailures >= Core.Runtime.SurveyMaintenanceService.MaxUpkeepFailures ? true : (bool?)null,
            });
        }

        return Json(new
        {
            survey = survey.Name,
            anonymous = page.IsAnonymous,
            count = page.Count,
            skip,
            responses = rows,
            note = page.HidesSmallStatusGroups
                ? "Statuses too few responses share are left out, so no one can be recognized."
                : rows.Count == 0 ? "No response matches these filters." : null,
        });
    }

    // The collector's id, null when none is asked for, or empty when the survey has no such collector.
    private static async Task<string> FindCollectorIdAsync(IServiceProvider services, Survey survey, string reference, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        var collectors = await services.GetRequiredService<SurveyCollectorStore>().ListBySurveyAsync(survey.ItemId, cancellationToken);
        var match = collectors.FirstOrDefault(collector => string.Equals(collector.ItemId, reference, StringComparison.Ordinal))
            ?? collectors.FirstOrDefault(collector => string.Equals(collector.Name, reference, StringComparison.OrdinalIgnoreCase));

        return match?.ItemId ?? string.Empty;
    }
}
