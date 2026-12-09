using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Invitations;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Sends the invitations of an invitation list that were never sent, as the list's Send Invitations Not Sent Yet button
/// does. Addresses that opted out are skipped.
/// </summary>
public sealed class SendSurveyInvitationsTool : SurveyDistributionToolBase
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
    public override string Name => SurveysAIConstants.Tools.SendSurveyInvitations;

    /// <inheritdoc />
    public override string Description => "Sends the invitations of an invitation list that were never sent, on a survey whose invitations the user manages. Addresses that opted out of survey invitations are skipped. It says how many went out.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (_, collector, error) = await FindInvitationListAsync(services, user, arguments, "Nothing was sent", cancellationToken);

        if (collector is null)
        {
            return error;
        }

        var invitations = services.GetRequiredService<SurveyInvitationService>();
        int sent;

        try
        {
            sent = await invitations.SendPendingAsync(collector.ItemId, cancellationToken);
        }
        catch (SurveyAnonymitySecretUnreadableException)
        {
            return "Nothing was sent: the survey's anonymity secret can't be read on this server, so the invitations could not be sent. Reset it from the survey's Access tab; on a web farm, share the Data Protection keys across servers first.";
        }

        if (invitations.AnotherSendIsGoingOut)
        {
            return "Nothing was sent: another send of invitations is going out right now. Try again in a few minutes.";
        }

        return Json(new
        {
            invitationList = new { id = collector.ItemId, name = collector.Name },
            sent,
            message = $"{sent} invitations were sent. Addresses that opted out were skipped.",
            note = MailServerNote(invitations),
        });
    }

    /// <summary>
    /// Says why fewer e-mails went out than expected, when the mail server failed or refused some.
    /// </summary>
    /// <param name="invitations">The invitation service of the send.</param>
    /// <returns>The note, or <see langword="null"/>.</returns>
    internal static string MailServerNote(SurveyInvitationService invitations)
    {
        if (invitations.MailServerFailed)
        {
            return "The mail server didn't take the e-mails, so the rest wait. They are tried again with the hourly reminder run.";
        }

        return invitations.RefusedEmails > 0
            ? $"The mail server refused {invitations.RefusedEmails} of the e-mails. They are tried again with the hourly reminder run, and an address it refuses five times is shown as not delivered."
            : null;
    }
}
