using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.MailingLists.AI;

/// <summary>
/// Sends chosen members a new confirmation link, as the <b>Send a new confirmation link</b> action of the members page
/// does, through <see cref="IMailingListMemberService.ResendConfirmationAsync"/>; older links stop working. A member who
/// waits for no link is skipped, and an address that got several links in the last minutes is held back by the
/// confirmation throttle. The caller needs <b>Manage the members of mailing lists</b>.
/// </summary>
internal sealed class ResendMailingListConfirmationTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "resendMailingListConfirmation";

    /// <summary>
    /// The most members one call sends links to.
    /// </summary>
    public const int MaxMembers = 50;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "memberIds": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The ids of the members to send a new link, from listMailingListMembers with status pending, at most 50."
        }
      },
      "required": ["memberIds"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "E-mails chosen mailing list members a new link to confirm their address; their older links stop working. Only members who wait for a confirmation get one; an address that got several links in the last minutes is held back. Returns, per member, whether a link was sent, skipped or held back.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ManageMailingListMembers;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var memberIds = ReadStrings(arguments, "memberIds");

        if (memberIds.Count == 0)
        {
            return "Nothing was sent: give the members' ids. Use listMailingListMembers with status pending to find them.";
        }

        if (memberIds.Count > MaxMembers)
        {
            return $"Nothing was sent: give at most {MaxMembers} member ids in one call.";
        }

        var store = services.GetRequiredService<IMailingListMemberStore>();
        var memberService = services.GetRequiredService<IMailingListMemberService>();
        var results = new List<object>();
        var sent = 0;
        var skipped = 0;
        var heldBack = 0;

        foreach (var memberId in memberIds)
        {
            var member = await store.FindByIdAsync(memberId, cancellationToken);

            if (member is null)
            {
                results.Add(new { memberId, result = "notFound" });

                continue;
            }

            if (!MailingListVerification.CanResend(member))
            {
                skipped++;
                results.Add(new { memberId, result = "skipped", reason = $"The member is {ToCamel(member.Status.ToString())} and waits for no confirmation link." });

                continue;
            }

            if (await memberService.ResendConfirmationAsync(member.ItemId, cancellationToken))
            {
                sent++;
                results.Add(new { memberId, result = "sent" });

                continue;
            }

            heldBack++;
            results.Add(new { memberId, result = "heldBack", reason = "Several links went to the address in the last minutes, or the e-mail could not be sent. Try again later." });
        }

        return Json(new
        {
            sent,
            skipped,
            heldBack,
            members = results,
            message = sent == 0
                ? "No link was sent."
                : $"{sent} new confirmation {(sent == 1 ? "link was" : "links were")} e-mailed; older links stop working.",
        });
    }
}
