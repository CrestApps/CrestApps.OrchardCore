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
/// Lists the members of a mailing list with the search, status, sync and source filters of its members page, or every
/// membership of one e-mail address across the lists. It never returns the network address or browser a person signed up
/// or confirmed from. The caller needs <b>View the members of mailing lists</b>, the permission of the page.
/// </summary>
internal sealed class ListMailingListMembersTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMailingListMembers";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "listId": {
          "type": "string",
          "description": "The list's id, from listMailingLists. Required unless email is given."
        },
        "email": {
          "type": "string",
          "description": "One e-mail address: returns every list the address is on or signing up to, whatever its state. The other filters are ignored."
        },
        "status": {
          "type": "string",
          "enum": ["subscribed", "pending", "unsubscribed", "cleaned"],
          "description": "Only members in this state. Pending members wait for the confirmation of their address; cleaned ones bounced."
        },
        "syncState": {
          "type": "string",
          "enum": ["pending", "failed", "notSynced"],
          "description": "Only members whose last change waits for the provider (pending), failed to reach it (failed), or either (notSynced)."
        },
        "source": {
          "type": "string",
          "description": "Only members who joined this way: Widget, Admin, Import, Api, Workflow, Provider, PreferencesPage or Assistant."
        },
        "sourceName": {
          "type": "string",
          "description": "Only members who first signed up at this place, such as footer or blog."
        },
        "search": {
          "type": "string",
          "description": "A part of the e-mail address to look for."
        },
        "page": {
          "type": "integer",
          "description": "The page to return, from 1."
        },
        "pageSize": {
          "type": "integer",
          "description": "How many members per page, at most 50. Defaults to 20."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the members of one mailing list, newest change first, filtered by state, sync state, how they joined or a part of their address; or every list one e-mail address is on. Each member has its id, address, name, state, how and where it joined, when it was subscribed or left, and whether its last change reached the list's provider.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ViewMailingListMembers;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var lists = services.GetRequiredService<IMailingListManager>();
        var store = services.GetRequiredService<IMailingListMemberStore>();

        if (ReadString(arguments, "email") is { } email)
        {
            if (EmailAddresses.Normalize(email) is not { } normalized || !EmailAddresses.IsValid(email))
            {
                return $"Nothing was found: '{email}' is not one valid e-mail address.";
            }

            var memberships = await store.ListByEmailAsync(normalized, cancellationToken);
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            var items = new List<object>();

            foreach (var member in memberships.OrderByDescending(member => member.StatusChangedUtc))
            {
                if (!names.TryGetValue(member.ListId, out var listName))
                {
                    var list = await lists.FindByIdAsync(member.ListId, cancellationToken);

                    names[member.ListId] = listName = list?.DisplayText ?? list?.Name;
                }

                items.Add(await DescribeAsync(services, member, listName));
            }

            return Json(new
            {
                email = normalized,
                items,
                total = items.Count,
                note = items.Count == 0 ? "The address is on no mailing list." : null,
            });
        }

        if (ReadString(arguments, "listId") is not { } listId)
        {
            return "Nothing was found: give the list's id (from listMailingLists), or one e-mail address to find every list it is on.";
        }

        if (await lists.FindByIdAsync(listId, cancellationToken) is not { } found)
        {
            return $"Nothing was found: no mailing list has the id '{listId}'. Use listMailingLists to find it.";
        }

        if (!TryReadEnum<MailingListMemberStatus>(arguments, "status", out var status))
        {
            return "Nothing was found: status must be subscribed, pending, unsubscribed or cleaned.";
        }

        var syncState = ReadString(arguments, "syncState");
        MailingListSyncState? syncFilter = null;
        var notSyncedOnly = false;

        if (syncState is not null)
        {
            if (string.Equals(syncState, "notSynced", StringComparison.OrdinalIgnoreCase))
            {
                notSyncedOnly = true;
            }
            else if (Enum.TryParse<MailingListSyncState>(syncState, ignoreCase: true, out var parsed) && parsed != MailingListSyncState.Synced && Enum.IsDefined(parsed))
            {
                syncFilter = parsed;
            }
            else
            {
                return "Nothing was found: syncState must be pending, failed or notSynced.";
            }
        }

        var (page, pageSize) = ReadPaging(arguments);
        var (count, pageMembers) = await store.PageAsync(new MailingListMemberQuery
        {
            ListId = found.ItemId,
            Status = status,
            NotSyncedOnly = notSyncedOnly,
            SyncState = syncFilter,
            Source = ReadString(arguments, "source"),
            SourceName = ReadString(arguments, "sourceName"),
            Search = ReadString(arguments, "search"),
        }, (page - 1) * pageSize, pageSize, cancellationToken);

        var results = new List<object>();

        foreach (var member in pageMembers)
        {
            results.Add(await DescribeAsync(services, member, listName: null));
        }

        return Json(new
        {
            listId = found.ItemId,
            list = found.DisplayText ?? found.Name,
            items = results,
            total = count,
            page,
            pageSize,
            truncated = (page - 1) * pageSize + results.Count < count,
        });
    }

    private static async Task<object> DescribeAsync(IServiceProvider services, MailingListMember member, string listName)
        => new
        {
            id = member.ItemId,
            listId = member.ListId,
            list = listName,
            email = member.Contact?.Email ?? member.NormalizedEmail,
            name = member.Contact?.Name,
            status = ToCamel(member.Status.ToString()),
            source = member.Source,
            sourceName = member.SourceName,
            emailVerified = member.EmailVerifiedUtc is not null,
            statusChangedAt = await LocalTimeAsync(services, member.StatusChangedUtc),
            subscribedAt = await LocalTimeAsync(services, member.SubscribedUtc),
            unsubscribedAt = await LocalTimeAsync(services, member.UnsubscribedUtc),
            syncState = ToCamel(member.SyncState.ToString()),
            tags = member.Tags is { Count: > 0 } tags ? tags : null,
        };
}
