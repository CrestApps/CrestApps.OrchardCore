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
/// Reads one survey for a person who manages it: kind, status, published version, whether the draft has unpublished
/// changes, the access settings, the collectors, the response count, and the draft's logic in plain words with its
/// problems, as the logic overview page writes them. No secret is returned: neither the anonymity secret nor a collector's
/// link token or password. An anonymous survey's count follows the responses list's small-group rule.
/// </summary>
public sealed class GetSurveyTool : SurveysAIToolBase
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
    public override string Name => SurveysAIConstants.Tools.GetSurvey;

    /// <inheritdoc />
    public override string Description => "Reads one survey, poll or quiz the user manages: kind, status, published version, whether the draft has unpublished changes, who may respond and when (access settings), its collectors, how many responses it has (none shown for an anonymous survey below its minimum group size), and its logic in plain words with the problems to fix before publishing.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        // The logic and access pages are for the people who manage the survey.
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Manage, "Nothing was read", cancellationToken);

        if (survey is null)
        {
            return error;
        }

        var versions = services.GetRequiredService<SurveyVersionStore>();
        var collectors = await services.GetRequiredService<SurveyCollectorStore>().ListBySurveyAsync(survey.ItemId, cancellationToken);
        var published = string.IsNullOrEmpty(survey.PublishedVersionId) ? null : await versions.FindByIdAsync(survey.PublishedVersionId, cancellationToken);
        var logic = await services.GetRequiredService<SurveyLogicDescriber>().DescribeAsync(survey, cancellationToken);

        // An anonymous survey's count follows the responses list's small-group rule: none until enough people completed
        // it, and no status too few people share, so the count can't tell when one person answered.
        long? responses = SurveyAnonymity.IsAnonymous(survey)
            ? await services.GetRequiredService<SurveyAnonymousGroups>().CountShownAsync(survey, cancellationToken)
            : await services.GetRequiredService<ISurveyResponseQueries>().CountForSurveyAsync(survey.ItemId, cancellationToken);

        var access = survey.Access ?? new SurveyAccessSettings();
        var limits = access.Limits ?? new RespondentLimits();
        var collectorRows = new List<object>();

        foreach (var collector in collectors)
        {
            collectorRows.Add(new
            {
                id = collector.ItemId,
                name = collector.Name,
                kind = collector.Kind,
                status = collector.Status.ToString(),
                isDefault = collector.IsDefault,
                opens = await LocalTimeAsync(services, collector.OpensUtc),
                closes = await LocalTimeAsync(services, collector.ClosesUtc),
                maxResponses = collector.MaxResponses,
                hasPassword = !string.IsNullOrEmpty(collector.PasswordHash),
            });
        }

        return Json(new
        {
            id = survey.ItemId,
            name = survey.Name,
            title = survey.Title,
            description = survey.Description,
            kind = survey.Kind,
            status = survey.Status.ToString(),
            tags = survey.Tags,
            belongsToAnotherItem = survey.Owner is not null,
            publishedVersion = published is null ? null : new
            {
                number = published.Number,
                publishedAt = await LocalTimeAsync(services, published.PublishedUtc),
                notes = published.Notes,
            },
            hasUnpublishedChanges = survey.HasUnpublishedChanges,
            draftChangedAt = await LocalTimeAsync(services, survey.DraftModifiedUtc),
            closedAt = await LocalTimeAsync(services, survey.ClosedUtc),
            responses,
            responsesHidden = responses is null ? "Anonymous survey with fewer responses than its minimum group size." : null,
            access = new
            {
                audience = access.Audience.ToString(),
                audiences = access.AudienceIds,
                anonymity = access.Anonymity.ToString(),
                collectIpAddress = access.CollectIpAddress,
                opens = await LocalTimeAsync(services, access.OpensUtc),
                closes = await LocalTimeAsync(services, access.ClosesUtc),
                weeklySchedule = access.Schedule?.Days.ToDictionary(day => day.Key.ToString(), day => new
                {
                    mode = day.Value.Mode.ToString(),
                    from = day.Value.From?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                    to = day.Value.To?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                }),
                limits = new
                {
                    counts = limits.Counts.ToString(),
                    total = limits.Total,
                    perDay = limits.PerDay,
                    perWeek = limits.PerWeek,
                    perMonth = limits.PerMonth,
                    cooldownMinutes = limits.CooldownMinutes,
                    uniqueness = limits.Uniqueness.ToString(),
                },
                maxResponses = access.MaxResponses,
                requireCaptcha = access.RequireCaptcha,
                statement = access.Statement,
                incompleteExpiryHours = access.IncompleteExpiryHours,
                minimumGroupSize = access.MinimumGroupSize,

                // Whether the secret can be read, never the secret: an unreadable one refuses respondents until it is reset.
                anonymitySecretUnreadable = services.GetService<SurveyAnonymitySecrets>() is { } secrets && !secrets.CanReveal(survey),
            },
            retention = new
            {
                days = survey.Retention?.Days,
                action = (survey.Retention?.Action ?? RetentionAction.Delete).ToString(),
            },
            collectors = collectorRows,
            logic = new
            {
                pages = logic.Pages.Select(page => new { title = page.Title, lines = page.Lines }),
                endings = logic.Endings,
            },
            problems = logic.Problems.Select(problem => new { error = problem.IsError, message = problem.Message }),
            designer = AdminPath(services, $"surveys/{survey.ItemId}/design"),
        });
    }
}
