using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.MailingLists.AI;

/// <summary>
/// Queues members whose last change every attempt failed to send to the list's provider again, as the <b>Retry Sync</b>
/// action of the members page does, through <see cref="IMailingListMemberService.RetrySyncAsync"/>: chosen members, or
/// every failed member of one list. A member whose last change did not fail is left as it is. The caller needs
/// <b>Manage the members of mailing lists</b>.
/// </summary>
internal sealed class RetryMailingListSyncTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "retryMailingListSync";

    /// <summary>
    /// The most members one call queues again.
    /// </summary>
    public const int MaxMembers = 500;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "memberIds": {
          "type": "array",
          "items": { "type": "string" },
          "description": "The ids of the members to queue again, from listMailingListMembers with syncState failed."
        },
        "listId": {
          "type": "string",
          "description": "Instead of memberIds: queue every failed member of this list again, at most 500 at a time."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Queues mailing list members whose last change failed to reach the list's provider (such as Mailchimp) again, chosen members or every failed member of one list; the background task sends them within a few minutes. Members whose last change did not fail are left alone. Use getMailingListSyncStatus first to see why changes fail.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ManageMailingListMembers;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var memberIds = ReadStrings(arguments, "memberIds");
        var listId = ReadString(arguments, "listId");
        var store = services.GetRequiredService<IMailingListMemberStore>();
        var memberService = services.GetRequiredService<IMailingListMemberService>();

        if (memberIds.Count == 0)
        {
            if (listId is null)
            {
                return "Nothing was queued: give the members' ids, or the list's id to queue every failed member of it.";
            }

            if (await services.GetRequiredService<IMailingListManager>().FindByIdAsync(listId, cancellationToken) is not { } list)
            {
                return $"Nothing was queued: no mailing list has the id '{listId}'. Use listMailingLists to find it.";
            }

            if (list.IsLocal())
            {
                return $"Nothing was queued: '{list.DisplayText ?? list.Name}' is kept on the site, so its members are always synced.";
            }

            var (count, failed) = await store.PageAsync(new MailingListMemberQuery
            {
                ListId = list.ItemId,
                SyncState = MailingListSyncState.Failed,
            }, 0, MaxMembers, cancellationToken);

            memberIds = [.. failed.Select(member => member.ItemId)];

            if (memberIds.Count == 0)
            {
                return Json(new { queued = 0, message = $"No member of '{list.DisplayText ?? list.Name}' failed to sync." });
            }

            var queuedOfList = await RetryAsync(memberService, memberIds, cancellationToken);

            return Json(new
            {
                queued = queuedOfList,
                failedMembers = count,
                message = $"{queuedOfList} failed {(queuedOfList == 1 ? "member was" : "members were")} queued for the provider again; the background task sends them within a few minutes."
                    + (count > memberIds.Count ? $" {count - memberIds.Count} more failed members wait; call again for the next ones." : string.Empty),
            });
        }

        if (memberIds.Count > MaxMembers)
        {
            return $"Nothing was queued: give at most {MaxMembers} member ids in one call.";
        }

        var results = new List<object>();
        var queued = 0;

        foreach (var memberId in memberIds)
        {
            var member = await store.FindByIdAsync(memberId, cancellationToken);

            if (member is null || (listId is not null && member.ListId != listId))
            {
                results.Add(new { memberId, result = "notFound" });

                continue;
            }

            if (await memberService.RetrySyncAsync(member.ItemId, cancellationToken))
            {
                queued++;
                results.Add(new { memberId, result = "queued" });
            }
            else
            {
                results.Add(new { memberId, result = "skipped", reason = "Its last change did not fail." });
            }
        }

        return Json(new
        {
            queued,
            members = results,
            message = queued == 0
                ? "No member was queued: none of them failed to sync."
                : $"{queued} {(queued == 1 ? "member was" : "members were")} queued for the provider again; the background task sends them within a few minutes.",
        });
    }

    private static async Task<int> RetryAsync(IMailingListMemberService memberService, IEnumerable<string> memberIds, CancellationToken cancellationToken)
    {
        var queued = 0;

        foreach (var memberId in memberIds)
        {
            if (await memberService.RetrySyncAsync(memberId, cancellationToken))
            {
                queued++;
            }
        }

        return queued;
    }
}
