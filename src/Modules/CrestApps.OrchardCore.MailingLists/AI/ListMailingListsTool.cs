using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using QueryContext = CrestApps.Core.Models.QueryContext;

namespace CrestApps.OrchardCore.MailingLists.AI;

/// <summary>
/// Lists the mailing lists, as the Mailing Lists page does, each with its settings, its provider and how many members
/// are subscribed, pending, unsubscribed, cleaned and not yet synced. The caller needs <b>View the members of mailing
/// lists</b>, the permission of the page.
/// </summary>
internal sealed class ListMailingListsTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMailingLists";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "listId": {
          "type": "string",
          "description": "The id of one list to return, with its settings. Leave it out to list them all."
        },
        "search": {
          "type": "string",
          "description": "Only lists whose technical name holds this text."
        },
        "page": {
          "type": "integer",
          "description": "The page to return, from 1."
        },
        "pageSize": {
          "type": "integer",
          "description": "How many lists per page, at most 50. Defaults to 20."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the mailing lists people sign up to, each with its id, names, provider (kept on the site or at Mailchimp), whether it is offered, how sign-ups are confirmed, its consent text and how many members are subscribed, pending, unsubscribed, cleaned (bounced) and not yet synced to the provider.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ViewMailingListMembers;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var lists = services.GetRequiredService<IMailingListManager>();
        var members = services.GetRequiredService<IMailingListMemberStore>();
        var providers = services.GetRequiredService<IMailingListProviderResolver>();

        if (ReadString(arguments, "listId") is { } listId)
        {
            if (await lists.FindByIdAsync(listId, cancellationToken) is not { } list)
            {
                return $"Nothing was found: no mailing list has the id '{listId}'. Call {TheName} without a listId to find it.";
            }

            return Json(await DescribeAsync(services, list, members, providers, cancellationToken));
        }

        var (page, pageSize) = ReadPaging(arguments);
        var result = await lists.PageAsync(page, pageSize, new QueryContext
        {
            Name = ReadString(arguments, "search"),
        }, cancellationToken);

        var items = new List<object>();

        foreach (var list in result.Entries)
        {
            items.Add(await DescribeAsync(services, list, members, providers, cancellationToken));
        }

        return Json(new
        {
            items,
            total = result.Count,
            page,
            pageSize,
            truncated = (page - 1) * pageSize + items.Count < result.Count,
        });
    }

    private static async Task<object> DescribeAsync(IServiceProvider services, MailingList list, IMailingListMemberStore members, IMailingListProviderResolver providers, CancellationToken cancellationToken)
    {
        var providerName = list.GetProviderName();
        var provider = providers.Find(providerName);

        return new
        {
            id = list.ItemId,
            name = list.Name,
            displayText = list.DisplayText,
            description = list.Description,
            provider = provider?.DisplayName?.Value ?? providerName,
            providerName,
            providerAvailable = provider is not null,
            keptOnTheSite = list.IsLocal(),
            isEnabled = list.IsEnabled,
            showOnPreferencesPage = list.ShowOnPreferencesPage,
            sendWelcomeEmail = list.SendWelcomeEmail,
            confirmation = ToCamel(list.Confirmation.ToString()),
            skipConfirmationForVerifiedUsers = list.SkipConfirmationForVerifiedUsers,
            confirmationLinkDays = Math.Max(1, (int)Math.Round(list.ConfirmationLinkLifetime.TotalDays)),
            consentText = list.ConsentText,
            consentTextVersion = list.ConsentTextVersion,
            members = new
            {
                subscribed = await members.CountAsync(list.ItemId, MailingListMemberStatus.Subscribed, cancellationToken),
                pending = await members.CountAsync(list.ItemId, MailingListMemberStatus.Pending, cancellationToken),
                unsubscribed = await members.CountAsync(list.ItemId, MailingListMemberStatus.Unsubscribed, cancellationToken),
                cleaned = await members.CountAsync(list.ItemId, MailingListMemberStatus.Cleaned, cancellationToken),
                notSynced = list.IsLocal() ? 0 : await members.CountNotSyncedAsync(list.ItemId, cancellationToken),
            },
            membersUrl = GetAdminPath(services, "MailingListMembersIndex", new { area = MailingListsConstants.Features.MailingLists, listId = list.ItemId }),
            editUrl = GetAdminPath(services, "MailingListsEdit", new { area = MailingListsConstants.Features.MailingLists, id = list.ItemId }),
        };
    }
}
