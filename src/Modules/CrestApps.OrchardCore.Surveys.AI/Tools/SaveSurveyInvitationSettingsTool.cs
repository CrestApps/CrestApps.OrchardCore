using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Invitations;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Creates an invitation list for a survey, or changes its settings, as the invitation list's Settings page does. Only
/// the values given change.
/// </summary>
public sealed class SaveSurveyInvitationSettingsTool : SurveyDistributionToolBase
{
    private const string Refused = "Nothing was saved";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "collectorId": { "type": "string", "description": "The id of the invitation list to change (from listSurveyCollectors). Leave it out to create a list." },
            "survey": { "type": "string", "description": "To create a list: the survey's technical name or id." },
            "name": { "type": "string", "description": "The name staff see." },
            "subject": { "type": ["string", "null"], "description": "The e-mail subject, restricted Liquid; empty for the default subject." },
            "message": { "type": ["string", "null"], "description": "The e-mail message, restricted Liquid with Survey, Invitation and Link; empty for the default message." },
            "expiresAfterDays": { "type": ["integer", "null"], "description": "After how many days a personal link expires; 0 or null for never." },
            "reminderCount": { "type": "integer", "description": "The most reminders each person gets, 0 to 10." },
            "reminderEveryDays": { "type": "integer", "description": "How many days apart reminders go out, 1 to 90." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.SaveSurveyInvitationSettings;

    /// <inheritdoc />
    public override string Description => "Creates an invitation list for a survey whose invitations the user manages, or changes a list's name, e-mail subject and message, how many days a personal link lasts, and its reminders (how many and how many days apart). Only the values given change. It sends nothing.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var lists = services.GetRequiredService<SurveyInvitationListManager>();
        var collectorId = Read(arguments, "collectorId");
        Survey survey;
        SurveyCollector collector = null;
        SurveyInvitationListSettings settings;

        if (collectorId is null)
        {
            string error;
            (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.ManageInvitations, Refused, cancellationToken);

            if (survey is null)
            {
                return error;
            }

            settings = new SurveyInvitationListSettings { Name = lists.DefaultName };
        }
        else
        {
            (survey, collector) = await lists.FindManagedListAsync(user, collectorId, cancellationToken);

            if (collector is null)
            {
                return $"{Refused}: there is no invitation list '{collectorId}' whose invitations the user may manage. Find it with {SurveysAIConstants.Tools.ListSurveyCollectors}.";
            }

            settings = SurveyInvitationListManager.Read(collector);
        }

        if (Read(arguments, "name") is { } name)
        {
            settings.Name = name;
        }

        if (Has(arguments, "subject"))
        {
            settings.Subject = Read(arguments, "subject");
        }

        if (Has(arguments, "message"))
        {
            settings.Message = Read(arguments, "message");
        }

        if (Has(arguments, "expiresAfterDays"))
        {
            settings.ExpiresAfterDays = ReadInt(arguments, "expiresAfterDays") is > 0 and var days ? days : null;
        }

        if (ReadInt(arguments, "reminderCount") is { } count)
        {
            settings.ReminderCount = count;
        }

        if (ReadInt(arguments, "reminderEveryDays") is { } every)
        {
            settings.ReminderEveryDays = every;
        }

        IReadOnlyList<SurveyFieldError> errors;

        if (collector is null)
        {
            (collector, errors) = await lists.CreateAsync(user, survey, settings, cancellationToken);
        }
        else
        {
            errors = await lists.SaveSettingsAsync(collector, settings, cancellationToken);
        }

        if (errors.Count > 0)
        {
            return Refusal(Refused, errors);
        }

        var saved = SurveyInvitationListManager.Read(collector);

        return Json(new
        {
            message = collectorId is null
                ? $"The invitation list was created. Add people to it with {SurveysAIConstants.Tools.InviteToSurvey}."
                : "The invitation settings were saved.",
            invitationList = new
            {
                id = collector.ItemId,
                name = saved.Name,
                status = collector.Status == CollectorStatus.Open ? "open" : "closed",
                subject = saved.Subject,
                message = saved.Message,
                expiresAfterDays = saved.ExpiresAfterDays,
                reminderCount = saved.ReminderCount,
                reminderEveryDays = saved.ReminderEveryDays,
                invitationsPage = AdminPath(services, $"surveys/invitations/{collector.ItemId}"),
            },
        });
    }
}
