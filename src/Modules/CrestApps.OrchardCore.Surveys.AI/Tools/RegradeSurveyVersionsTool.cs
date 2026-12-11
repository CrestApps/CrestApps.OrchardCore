using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Scores every completed response of chosen versions of a survey again with one version's answer key, as the Regrade
/// versions page does: only for someone who may grade the survey and change given scores, and never by a grader who has a
/// response in one of those versions. Pass or fail can change for many people.
/// </summary>
public sealed class RegradeSurveyVersionsTool : SurveyResponsesToolBase
{
    private const string Refused = "Nothing was scored again";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "versions": { "type": "array", "items": { "type": "integer" }, "description": "The published version numbers whose completed responses are scored again." },
            "keyVersion": { "type": "integer", "description": "Optional. The version number whose answer key is used. Default: the published version." },
            "reason": { "type": "string", "description": "Why the responses are scored again. It is kept in each response's score history." }
          },
          "required": ["survey", "versions", "reason"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.RegradeSurveyVersions;

    /// <inheritdoc />
    public override string Description => "Scores every completed response of chosen versions of a survey again with one version's answer key, for example after a key was fixed. Pass or fail can change for many people. Needs the right to change given scores.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var reference = Read(arguments, "survey");
        var survey = await FindSurveyAsync(services, reference, cancellationToken);

        if (survey is null)
        {
            return $"{Refused}: there is no survey '{reference}'. Find it with {SurveysAIConstants.Tools.ListSurveys}.";
        }

        var rules = services.GetRequiredService<SurveyGradingRules>();

        if (!await rules.CanGradeSurveyAsync(user, survey, cancellationToken) || !await rules.CanChangeScoresAsync(user, survey, null, cancellationToken))
        {
            return $"{Refused}: the user isn't allowed to change given scores on the survey '{survey.Name}'.";
        }

        var reason = Read(arguments, "reason");

        if (reason is null)
        {
            return $"{Refused}: say why the responses are scored again.";
        }

        var rows = await services.GetRequiredService<SurveyVersionStore>().ListRowsAsync(survey.ItemId, cancellationToken);
        var numbers = ReadStrings(arguments, "versions")
            .Select(text => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : (int?)null)
            .ToList();

        if (numbers.Count == 0 || numbers.Any(number => number is null))
        {
            return $"{Refused}: give the version numbers whose responses are scored again.";
        }

        var unknown = numbers.Where(number => !rows.Any(row => row.Number == number)).ToList();

        if (unknown.Count > 0)
        {
            return $"{Refused}: the survey '{survey.Name}' has no version {string.Join(", ", unknown)}. Its versions are {string.Join(", ", rows.Select(row => row.Number).Order())}.";
        }

        var keyNumber = ReadInt(arguments, "keyVersion");
        var keyVersionId = keyNumber is { } key
            ? rows.FirstOrDefault(row => row.Number == key)?.ItemId
            : survey.PublishedVersionId;

        if (string.IsNullOrEmpty(keyVersionId))
        {
            return keyNumber is null
                ? $"{Refused}: the survey '{survey.Name}' has no published version; say which version's key is used."
                : $"{Refused}: the survey '{survey.Name}' has no version {keyNumber}.";
        }

        var fromIds = rows.Where(row => numbers.Contains(row.Number)).Select(row => row.ItemId).ToList();

        // Nobody regrades their own work, so a grader who answered one of these versions leaves the regrade to someone else.
        if (await rules.HasOwnResponseAsync(user, survey, fromIds, cancellationToken))
        {
            return $"{Refused}: the user has a response in one of these versions. Someone else must score them again.";
        }

        var result = await services.GetRequiredService<ISurveyGradingService>().RegradeVersionsAsync(survey.ItemId, fromIds, keyVersionId, SurveyUserIds.Of(user), reason, cancellationToken);

        return Json(new
        {
            survey = survey.Name,
            scoredAgain = result.Count,
            keptTheirScores = result.SkippedQuestions.Count == 0
                ? null
                : result.SkippedQuestions.Select(question => new { question = question.Title, version = question.VersionNumber }),
            note = result.SkippedQuestions.Count == 0
                ? null
                : "These questions kept their scores because the key names choices their version does not have. Grade them by hand if they need a change.",
        });
    }
}
