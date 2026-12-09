using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.MailingLists.AI;

/// <summary>
/// Unsubscribes members, as the <b>Unsubscribe</b> action of the members page does, through
/// <see cref="IMailingListMemberService.UnsubscribeAsync"/>: chosen members from their lists, or one address from one list
/// or from every list. The list's provider is told, and only the person's own new sign-up brings an address back. The caller
/// needs <b>Manage the members of mailing lists</b>.
/// </summary>
internal sealed class UnsubscribeMailingListMembersTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "unsubscribeMailingListMembers";

    /// <summary>
    /// The most members one call unsubscribes.
    /// </summary>
    public const int MaxMembers = 100;

    private const string DefaultReason = "Unsubscribed by an administrator.";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "memberIds": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The ids of the members to unsubscribe, from listMailingListMembers, at most 100. Each leaves its own list."
        },
        "email": {
          "type": "string",
          "description": "Instead of memberIds: one e-mail address to unsubscribe, from listId, or from every list it is on when listId is left out."
        },
        "listId": {
          "type": "string",
          "description": "With email: the list to leave. With memberIds: members of other lists are skipped."
        },
        "reason": {
          "type": "string",
          "description": "Why, as the user said it; kept on each member. Defaults to 'Unsubscribed by an administrator.'"
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Unsubscribes mailing list members, as the Unsubscribe action of the members page does: chosen members from their lists, or one e-mail address from one list or every list. The list's provider is told. It cannot be undone from here: only the person's own new sign-up, confirmed by e-mail, brings an address back.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ManageMailingListMembers;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var memberIds = ReadStrings(arguments, "memberIds");
        var email = ReadString(arguments, "email");
        var listId = ReadString(arguments, "listId");
        var reason = ReadString(arguments, "reason") ?? DefaultReason;
        var lists = services.GetRequiredService<IMailingListManager>();
        var memberService = services.GetRequiredService<IMailingListMemberService>();

        if (listId is not null && await lists.FindByIdAsync(listId, cancellationToken) is null)
        {
            return $"Nothing was unsubscribed: no mailing list has the id '{listId}'. Use listMailingLists to find it.";
        }

        if (memberIds.Count == 0)
        {
            if (email is null)
            {
                return "Nothing was unsubscribed: give the members' ids (from listMailingListMembers), or one e-mail address.";
            }

            if (!EmailAddresses.IsValid(email))
            {
                return $"Nothing was unsubscribed: '{email}' is not one valid e-mail address.";
            }

            var changed = await memberService.UnsubscribeAsync(listId, email, MailingListMemberSources.Admin, reason, cancellationToken);

            return Json(new
            {
                unsubscribed = changed,
                message = changed == 0
                    ? listId is null
                        ? "Nothing changed: the address is subscribed to no list, or signing up to none."
                        : "Nothing changed: the address is not subscribed to that list, or signing up to it."
                    : $"The address left {changed} {(changed == 1 ? "list" : "lists")}. The lists' providers are told. Only the person's own new sign-up brings it back.",
            });
        }

        if (memberIds.Count > MaxMembers)
        {
            return $"Nothing was unsubscribed: give at most {MaxMembers} member ids in one call.";
        }

        var store = services.GetRequiredService<IMailingListMemberStore>();
        var results = new List<object>();
        var total = 0;

        foreach (var memberId in memberIds)
        {
            var member = await store.FindByIdAsync(memberId, cancellationToken);

            if (member is null || (listId is not null && member.ListId != listId))
            {
                results.Add(new { memberId, result = "notFound" });

                continue;
            }

            if (member.Status is not (MailingListMemberStatus.Subscribed or MailingListMemberStatus.Pending))
            {
                results.Add(new { memberId, result = "alreadyLeft", status = ToCamel(member.Status.ToString()) });

                continue;
            }

            var changed = await memberService.UnsubscribeAsync(member.ListId, member.NormalizedEmail, MailingListMemberSources.Admin, reason, cancellationToken);

            total += changed;
            results.Add(new { memberId, result = changed > 0 ? "unsubscribed" : "unchanged" });
        }

        return Json(new
        {
            unsubscribed = total,
            members = results,
            message = total == 0
                ? "No membership was changed."
                : $"{total} {(total == 1 ? "membership was" : "memberships were")} unsubscribed. The lists' providers are told. Only the person's own new sign-up brings an address back.",
        });
    }
}
