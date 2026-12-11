using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Invitations;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Adds people to an invitation list, as the Invite People page does: users by user name, the members of a user audience
/// or a cohort, and e-mail addresses; and sends their invitations when asked. Addresses that opted out are skipped when
/// the invitations go out. It never returns a personal link.
/// </summary>
public sealed class InviteToSurveyTool : SurveyDistributionToolBase
{
    private const string Refused = "Nobody was invited";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "collectorId": { "type": "string", "description": "The id of the invitation list (from listSurveyCollectors)." },
            "survey": { "type": "string", "description": "Instead of collectorId: the survey's technical name or id, when it has exactly one invitation list." },
            "userNames": { "type": "array", "items": { "type": "string" }, "description": "User names of users to invite." },
            "audience": { "type": "string", "description": "The name of a user audience whose members to invite: one the survey is for, or any with Manage user audiences." },
            "cohort": { "type": "string", "description": "The id or name of a cohort whose members to invite (needs Manage cohorts)." },
            "emails": { "type": "array", "items": { "type": "string" }, "description": "E-mail addresses to invite, each 'address' or 'Name, address'." },
            "sendNow": { "type": "boolean", "description": "True sends the invitations now. Leave it out or false to only add the people; send later with sendSurveyInvitations." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.InviteToSurvey;

    /// <inheritdoc />
    public override string Description => "Adds users, the members of a user audience or a cohort, or e-mail addresses to an invitation list of a survey whose invitations the user manages, and sends the invitations now only when asked. Addresses that opted out of survey invitations are skipped when the invitations go out. It never returns personal links.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (survey, collector, error) = await FindInvitationListAsync(services, user, arguments, Refused, cancellationToken);

        if (collector is null)
        {
            return error;
        }

        var cohortId = Read(arguments, "cohort");

        // A cohort can be named as people know it; the page picks it by id.
        if (cohortId is not null && services.GetService<IEnumerable<ICohortService>>()?.FirstOrDefault() is { } cohorts
            && await cohorts.FindByIdAsync(cohortId, cancellationToken) is null
            && await cohorts.FindByNameAsync(cohortId, cancellationToken) is { } named)
        {
            cohortId = named.CohortId;
        }

        var sendNow = ReadBool(arguments, "sendNow") == true;
        var outcome = await services.GetRequiredService<SurveyInvitationListManager>().InviteAsync(user, survey, collector, new SurveyInviteRequest
        {
            UserNames = ReadStrings(arguments, "userNames"),
            Audience = Read(arguments, "audience"),
            CohortId = cohortId,
            Emails = ReadEmails(arguments),
            SendNow = sendNow,
        }, cancellationToken);

        if (outcome.Errors.Count > 0)
        {
            return Refusal(Refused, outcome.Errors);
        }

        if (outcome.SecretUnreadable)
        {
            return "Nothing was sent: the survey's anonymity secret can't be read on this server, so the invitations could not be sent. Reset it from the survey's Access tab; on a web farm, share the Data Protection keys across servers first.";
        }

        var invitations = services.GetRequiredService<SurveyInvitationService>();
        var notes = new List<string>();

        if (outcome.Truncated)
        {
            notes.Add($"Only the first {SurveyInvitationListManager.MaxRecipients} of {outcome.Requested} people were invited; invite the rest in another call.");
        }

        if (outcome.AlreadyCompleted > 0)
        {
            notes.Add($"{outcome.AlreadyCompleted} people had already completed the survey through this list and were not invited again.");
        }

        if (outcome.LeftAsTheyWere > 0)
        {
            notes.Add($"{outcome.LeftAsTheyWere} people were already on the list and were left as they were, because another send of invitations was going out. Invite them again in a few minutes.");
        }

        if (sendNow)
        {
            if (outcome.OptedOut > 0)
            {
                notes.Add($"{outcome.OptedOut} invitations were not sent because their address opted out of survey invitations or must not be contacted.");
            }

            if (outcome.Waiting > 0)
            {
                notes.Add($"{outcome.Waiting} invitations will be sent later: today's e-mail limit was reached, another send was still going out, or the mail server didn't take them. They go out by themselves with the hourly reminder run.");
            }

            if (invitations.MailServerFailed)
            {
                notes.Add("The mail server didn't take the e-mails, so the rest wait; they are tried again with the hourly reminder run.");
            }
            else if (invitations.RefusedEmails > 0)
            {
                notes.Add($"The mail server refused {invitations.RefusedEmails} of the e-mails; they are tried again with the hourly reminder run.");
            }
        }
        else
        {
            notes.Add($"Nothing was sent yet. Send the invitations with {SurveysAIConstants.Tools.SendSurveyInvitations}; addresses that opted out are skipped then.");
        }

        return Json(new
        {
            invitationList = new { id = collector.ItemId, name = collector.Name },
            survey = survey.Name,
            invited = outcome.Invited,
            sentNow = outcome.Sent,
            waiting = outcome.Waiting,
            optedOut = outcome.OptedOut,
            alreadyCompleted = outcome.AlreadyCompleted,
            leftAsTheyWere = outcome.LeftAsTheyWere,
            notes,
        });
    }

    private static List<string> ReadEmails(AIFunctionArguments arguments)
    {
        // A list of addresses, each "address" or "Name, address"; one text is split by lines and semicolons as the page
        // splits it, never by commas, which separate a name from its address.
        if (ReadNode(arguments, "emails") is System.Text.Json.Nodes.JsonArray array)
        {
            return array
                .Select(item => item?.ToString())
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item.Trim())
                .ToList();
        }

        return SurveyInvitationListManager.SplitEmails(Read(arguments, "emails")).ToList();
    }
}
