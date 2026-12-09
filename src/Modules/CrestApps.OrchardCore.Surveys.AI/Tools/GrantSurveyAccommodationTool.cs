using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Gives a user or a user audience extra minutes, extra attempts or another window on a survey, optionally for one
/// context such as a course, as the Grant Accommodation page does.
/// </summary>
public sealed class GrantSurveyAccommodationTool : SurveyDistributionToolBase
{
    private const string Refused = "Nothing was granted";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." },
            "userName": { "type": "string", "description": "The user name of the person it is for." },
            "audience": { "type": "string", "description": "Instead of userName: the name of the user audience it is for." },
            "extraMinutes": { "type": "integer", "description": "Extra minutes on the time limit." },
            "extraAttempts": { "type": "integer", "description": "Extra attempts." },
            "opens": { "type": "string", "description": "Optional. Another opening time, as a local date and time in the user's time zone such as 2026-12-10T09:00." },
            "closes": { "type": "string", "description": "Optional. Another closing time, as a local date and time in the user's time zone." },
            "contextKind": { "type": "string", "description": "Optional. The kind of record it is limited to, such as a course; with contextId." },
            "contextId": { "type": "string", "description": "Optional. The id of the record it is limited to; with contextKind." },
            "reason": { "type": "string", "description": "Why it is granted. Required." }
          },
          "required": ["survey", "reason"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.GrantSurveyAccommodation;

    /// <inheritdoc />
    public override string Description => "Gives a user (by user name) or a user audience extra minutes, extra attempts or another opening and closing time on a survey or quiz whose accommodations the user manages, optionally only for one context such as a course, with a reason.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.ManageOverrides, Refused, cancellationToken);

        if (survey is null)
        {
            return error;
        }

        var (opens, opensError) = await ReadLocalTimeAsync(services, arguments, "opens");
        var (closes, closesError) = await ReadLocalTimeAsync(services, arguments, "closes");

        if ((opensError ?? closesError) is { } timeError)
        {
            return $"{Refused}: {timeError}";
        }

        var (granted, errors) = await services.GetRequiredService<SurveyOverrideEditor>().GrantAsync(user, survey, new SurveyOverrideGrant
        {
            UserName = Read(arguments, "userName"),
            AudienceId = Read(arguments, "audience"),
            ContextKind = Read(arguments, "contextKind"),
            ContextId = Read(arguments, "contextId"),
            ExtraMinutes = ReadInt(arguments, "extraMinutes") ?? 0,
            ExtraAttempts = ReadInt(arguments, "extraAttempts") ?? 0,
            Opens = opens,
            Closes = closes,
            Reason = Read(arguments, "reason"),
        }, cancellationToken);

        if (granted is null)
        {
            return Refusal(Refused, errors);
        }

        return Json(new
        {
            message = "The accommodation was granted.",
            accommodation = new
            {
                id = granted.ItemId,
                survey = survey.Name,
                userName = granted.UserId is null ? null : Read(arguments, "userName"),
                audience = granted.AudienceId,
                context = granted.Context is { } context ? new { kind = context.Kind, id = context.Id } : null,
                extraMinutes = granted.ExtraMinutes,
                extraAttempts = granted.ExtraAttempts,
                opens = await LocalTimeAsync(services, granted.OpensUtc),
                closes = await LocalTimeAsync(services, granted.ClosesUtc),
                reason = granted.Reason,
            },
        });
    }
}
