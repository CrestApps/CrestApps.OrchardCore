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
/// Erases every membership of an e-mail address on every list, for a privacy request, as the <b>Erase</b> action of the
/// members page does, through <see cref="IMailingListMemberService.EraseAsync"/>: the members and their evidence of consent
/// are deleted, and each outside provider (Mailchimp) is asked to delete the address for good, after which it can never be
/// imported there again. The caller needs <b>Manage the members of mailing lists</b>.
/// </summary>
internal sealed class EraseMailingListAddressTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "eraseMailingListAddress";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "email": {
          "type": "string",
          "description": "The e-mail address to erase from every list, exactly as the user gave it."
        },
        "memberId": {
          "type": "string",
          "description": "Instead of email: a member's id, from listMailingListMembers; its address is erased from every list."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Erases every mailing list membership of one e-mail address, on every list, for a privacy request: the members and their evidence of consent are deleted, and an outside provider such as Mailchimp deletes the address for good, so it can never be imported there again. This cannot be undone. To stop e-mails only, unsubscribe instead.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ManageMailingListMembers;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var store = services.GetRequiredService<IMailingListMemberStore>();
        string normalized;

        if (ReadString(arguments, "memberId") is { } memberId)
        {
            if (await store.FindByIdAsync(memberId, cancellationToken) is not { } member)
            {
                return $"Nothing was erased: no mailing list member has the id '{memberId}'. Use listMailingListMembers to find it.";
            }

            normalized = member.NormalizedEmail;
        }
        else if (ReadString(arguments, "email") is { } email)
        {
            if (!EmailAddresses.IsValid(email))
            {
                return $"Nothing was erased: '{email}' is not one valid e-mail address.";
            }

            normalized = EmailAddresses.Normalize(email);
        }
        else
        {
            return "Nothing was erased: give the e-mail address, or a member's id.";
        }

        var memberships = await store.ListByEmailAsync(normalized, cancellationToken);

        if (memberships.Count == 0)
        {
            return Json(new { erased = 0, message = "Nothing was erased: the address is on no mailing list." });
        }

        // Read before the erasure: the outside providers that delete the address for good, as the page's confirmation names them.
        var lists = services.GetRequiredService<IMailingListManager>();
        var providers = services.GetRequiredService<IMailingListProviderResolver>();
        var listNames = new List<string>();
        var outside = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);

        foreach (var listId in memberships.Select(membership => membership.ListId).Distinct(StringComparer.Ordinal))
        {
            if (await lists.FindByIdAsync(listId, cancellationToken) is not { } list)
            {
                continue;
            }

            listNames.Add(list.DisplayText ?? list.Name);

            if (!list.IsLocal())
            {
                outside.Add(providers.Find(list.GetProviderName())?.DisplayName?.Value ?? list.GetProviderName());
            }
        }

        var erased = await services.GetRequiredService<IMailingListMemberService>().EraseAsync(normalized, cancellationToken);

        return Json(new
        {
            erased,
            lists = listNames,
            providersAskedToDelete = outside.Count == 0 ? null : outside.ToArray(),
            message = outside.Count == 0
                ? $"{erased} {(erased == 1 ? "membership" : "memberships")} of the address {(erased == 1 ? "was" : "were")} erased, with their evidence of consent."
                : $"{erased} {(erased == 1 ? "membership" : "memberships")} of the address {(erased == 1 ? "was" : "were")} erased, with their evidence of consent. {string.Join(", ", outside)} {(outside.Count == 1 ? "was" : "were")} asked to delete the address for good; it can never be imported there again.",
        });
    }
}
