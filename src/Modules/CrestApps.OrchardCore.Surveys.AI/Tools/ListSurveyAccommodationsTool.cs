using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Lists the accommodations of a survey and who they are for, as the survey's Accommodations page does.
/// </summary>
public sealed class ListSurveyAccommodationsTool : SurveyDistributionToolBase
{
    private const int DefaultTake = 25;
    private const int MaxTake = 100;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "skip": { "type": "integer", "description": "Optional. How many to skip, to read the next page." },
            "take": { "type": "integer", "description": "Optional. How many to return, at most 100; 25 by default." }
          },
          "required": ["survey"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.ListSurveyAccommodations;

    /// <inheritdoc />
    public override string Description => "Lists the accommodations of a survey or quiz whose accommodations the user manages: who each is for (a user or a user audience), the extra minutes and attempts or other window it gives, the context it is limited to, the reason, who granted it and when (times in the user's time zone).";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.ManageOverrides, "Nothing was listed", cancellationToken);

        if (survey is null)
        {
            return error;
        }

        var skip = Math.Max(0, ReadInt(arguments, "skip") ?? 0);
        var take = Math.Clamp(ReadInt(arguments, "take") ?? DefaultTake, 1, MaxTake);
        var (count, items) = await services.GetRequiredService<SurveyOverrideStore>().PageBySurveyAsync(survey.ItemId, skip, take, cancellationToken);

        // The users named on the page are looked up in one query, as the page does.
        var userNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var userIds = items.SelectMany(item => new[] { item.UserId, item.Actor }).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();

        if (userIds.Count > 0 && services.GetService<IUserSearchService>() is { } userSearch)
        {
            foreach (var found in await userSearch.GetAsync(userIds, cancellationToken))
            {
                userNames[found.UserId] = found.UserName;
            }
        }

        var rows = new List<object>();

        foreach (var item in items)
        {
            rows.Add(new
            {
                id = item.ItemId,
                userName = string.IsNullOrEmpty(item.UserId) ? null : userNames.GetValueOrDefault(item.UserId) ?? item.UserId,
                audience = string.IsNullOrEmpty(item.UserId) ? item.AudienceId : null,
                context = item.Context is { } context ? new { kind = context.Kind, id = context.Id } : null,
                extraMinutes = item.ExtraMinutes,
                extraAttempts = item.ExtraAttempts,
                opens = await LocalTimeAsync(services, item.OpensUtc),
                closes = await LocalTimeAsync(services, item.ClosesUtc),
                reason = item.Reason,
                grantedBy = string.IsNullOrEmpty(item.Actor) ? null : userNames.GetValueOrDefault(item.Actor),
                granted = await LocalTimeAsync(services, item.CreatedUtc),
            });
        }

        return Json(new
        {
            survey = survey.Name,
            total = count,
            skip,
            accommodations = rows,
            more = skip + rows.Count < count,
        });
    }
}
