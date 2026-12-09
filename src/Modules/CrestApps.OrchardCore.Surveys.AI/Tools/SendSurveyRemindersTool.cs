using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Invitations;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Reminds, now, everyone on an invitation list who has not completed the survey, as the list's Send Reminders Now button
/// does. Addresses that opted out are skipped.
/// </summary>
public sealed class SendSurveyRemindersTool : SurveyDistributionToolBase
{
    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "collectorId": { "type": "string", "description": "The id of the invitation list (from listSurveyCollectors)." },
            "survey": { "type": "string", "description": "Instead of collectorId: the survey's technical name or id, when it has exactly one invitation list." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.SendSurveyReminders;

    /// <inheritdoc />
    public override string Description => "Sends a reminder now to everyone on an invitation list who has not completed the survey, on a survey whose invitations the user manages. Addresses that opted out are skipped. It says how many reminders went out.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (_, collector, error) = await FindInvitationListAsync(services, user, arguments, "No reminder was sent", cancellationToken);

        if (collector is null)
        {
            return error;
        }

        var invitations = services.GetRequiredService<SurveyInvitationService>();
        int sent;

        try
        {
            sent = await invitations.RemindAsync(collector.ItemId, force: true, cancellationToken);
        }
        catch (SurveyAnonymitySecretUnreadableException)
        {
            return "No reminder was sent: the survey's anonymity secret can't be read on this server. Reset it from the survey's Access tab; on a web farm, share the Data Protection keys across servers first.";
        }

        return Json(new
        {
            invitationList = new { id = collector.ItemId, name = collector.Name },
            sent,
            message = invitations.AnotherSendIsGoingOut
                ? $"{sent} reminders were sent. Another send of invitations was going out at the same time, so some people may not have been reminded now; the hourly reminder run reminds them when they are due, or try again in a few minutes."
                : $"{sent} reminders were sent.",
            note = invitations.AnotherSendIsGoingOut ? null : SendSurveyInvitationsTool.MailServerNote(invitations),
        });
    }
}
