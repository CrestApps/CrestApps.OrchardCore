using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Core.Sync;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.MailingLists.AI;

/// <summary>
/// Tells how the lists kept at an outside provider (Mailchimp) are in sync: whether the provider is on and set up, how
/// many members' changes wait for it or failed to reach it (with the last error), and when the daily reconciliation last
/// brought the provider's own changes back. The caller needs <b>View the members of mailing lists</b>.
/// </summary>
internal sealed class GetMailingListSyncStatusTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getMailingListSyncStatus";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "listId": {
          "type": "string",
          "description": "One list's id, from listMailingLists. Leave it out for every list kept at an outside provider."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Tells, for the mailing lists kept at an outside provider such as Mailchimp, whether the provider is on and set up, how many members' changes wait for the provider or failed to reach it, the last error, and when the reconciliation last brought the provider's own unsubscribes and bounces back. Lists kept on the site are always in sync.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ViewMailingListMembers;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<IMailingListManager>();
        IEnumerable<MailingList> lists;

        if (ReadString(arguments, "listId") is { } listId)
        {
            if (await manager.FindByIdAsync(listId, cancellationToken) is not { } list)
            {
                return $"Nothing was found: no mailing list has the id '{listId}'. Use listMailingLists to find it.";
            }

            if (list.IsLocal())
            {
                return Json(new
                {
                    listId = list.ItemId,
                    list = list.DisplayText ?? list.Name,
                    keptOnTheSite = true,
                    message = "The list is kept on the site, so its members are always in sync.",
                });
            }

            lists = [list];
        }
        else
        {
            lists = (await manager.GetAllAsync(cancellationToken)).Where(list => !list.IsLocal());
        }

        var store = services.GetRequiredService<IMailingListMemberStore>();
        var providers = services.GetRequiredService<IMailingListProviderResolver>();
        var items = new List<object>();

        foreach (var list in lists.OrderBy(list => list.DisplayText ?? list.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var providerName = list.GetProviderName();
            var provider = providers.Find(providerName);
            var (failedCount, failed) = await store.PageAsync(new MailingListMemberQuery { ListId = list.ItemId, SyncState = MailingListSyncState.Failed }, 0, 1, cancellationToken);
            var (waitingCount, waiting) = await store.PageAsync(new MailingListMemberQuery { ListId = list.ItemId, SyncState = MailingListSyncState.Pending }, 0, 1, cancellationToken);
            var reconciliation = list.TryGet<MailingListReconciliationState>(out var kept) ? kept : null;

            items.Add(new
            {
                listId = list.ItemId,
                list = list.DisplayText ?? list.Name,
                provider = provider?.DisplayName?.Value ?? providerName,
                providerOn = provider is not null,
                providerSetUp = provider is not null && await provider.IsConfiguredAsync(cancellationToken),
                waiting = waitingCount,
                failed = failedCount,
                lastFailure = failed.Count > 0 ? failed[0].SyncError : null,
                lastWaitReason = waiting.Count > 0 ? waiting[0].SyncError : null,
                lastReconciledAt = await LocalTimeAsync(services, reconciliation?.LastRunUtc),
                lastReconciliationChanges = reconciliation?.LastRunUtc is null ? (int?)null : reconciliation.LastApplied,
                lastReconciliationError = reconciliation?.LastError,
            });
        }

        return Json(new
        {
            items,
            note = items.Count == 0
                ? "Every list is kept on the site, so every member is in sync."
                : "Members whose changes failed are sent again with retryMailingListSync; testMailchimpConnection checks the Mailchimp settings.",
        });
    }
}
