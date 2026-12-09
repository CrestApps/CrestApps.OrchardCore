using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.MailingLists.AI;

/// <summary>
/// Reads one member of a mailing list as its page shows it: its state, how it joined, the evidence of the person's consent
/// (the text and version they agreed to, where and when, who added them, when they confirmed), its sync with the list's
/// provider, and the link to download the proof of consent. It never returns the network address or browser the person
/// signed up or confirmed from, a verification value, or the values of the member's profile fields (such as a welcome
/// code), only their names. The caller needs <b>View the members of mailing lists</b>, the permission of the page.
/// </summary>
internal sealed class GetMailingListMemberTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getMailingListMember";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "memberId": {
          "type": "string",
          "description": "The member's id, from listMailingListMembers."
        }
      },
      "required": ["memberId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads one mailing list member: its state, how and where it joined, the evidence of the person's consent (the consent text and version, where and when they agreed, who added them, when they confirmed), whether its last change reached the list's provider, the names of its profile fields, and the link to download its proof of consent. The sign-up network address and browser are never shown.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ViewMailingListMembers;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "memberId") is not { } memberId)
        {
            return "Nothing was found: give the member's id. Use listMailingListMembers to find it.";
        }

        if (await services.GetRequiredService<IMailingListMemberStore>().FindByIdAsync(memberId, cancellationToken) is not { } member)
        {
            return $"Nothing was found: no mailing list member has the id '{memberId}'. Use listMailingListMembers to find it.";
        }

        var list = await services.GetRequiredService<IMailingListManager>().FindByIdAsync(member.ListId, cancellationToken);
        var providerName = list?.GetProviderName();
        var provider = providerName is null ? null : services.GetRequiredService<IMailingListProviderResolver>().Find(providerName);
        var consent = member.Consent;
        var routeValues = new { area = MailingListsConstants.Features.MailingLists, listId = member.ListId, id = member.ItemId };

        return Json(new
        {
            id = member.ItemId,
            listId = member.ListId,
            list = list?.DisplayText ?? list?.Name,
            email = member.Contact?.Email ?? member.NormalizedEmail,
            name = member.Contact?.Name,
            status = ToCamel(member.Status.ToString()),
            source = member.Source,
            sourceName = member.SourceName,
            belongsToAnAccount = !string.IsNullOrEmpty(member.UserId),
            emailVerifiedAt = await LocalTimeAsync(services, member.EmailVerifiedUtc),
            subscribedAt = await LocalTimeAsync(services, member.SubscribedUtc),
            unsubscribedAt = await LocalTimeAsync(services, member.UnsubscribedUtc),
            unsubscribeReason = member.UnsubscribeReason,
            statusChangedAt = await LocalTimeAsync(services, member.StatusChangedUtc),
            consent = consent is null
                ? null
                : new
                {
                    text = consent.Text,
                    textVersion = consent.TextVersion,
                    whereAgreed = consent.Form,
                    agreedAt = await LocalTimeAsync(services, consent.AgreedUtc),
                    addedBy = await UserNameAsync(services, consent.AddedByUserId),
                    confirmationSentAt = await LocalTimeAsync(services, consent.ConfirmationSentUtc),
                    confirmedAt = await LocalTimeAsync(services, consent.ConfirmedUtc),
                },
            provider = provider?.DisplayName?.Value ?? providerName,
            syncState = ToCamel(member.SyncState.ToString()),
            syncError = member.SyncState == MailingListSyncState.Synced ? null : member.SyncError,
            tags = member.Tags is { Count: > 0 } tags ? tags : null,
            profileFields = ProfileFields(services, member),
            proofOfConsentUrl = GetAdminPath(services, "MailingListMembersProofOfConsent", routeValues),
            detailsUrl = GetAdminPath(services, "MailingListMembersDetails", routeValues),
            note = "The member's history is on getTimeline with recordKind MailingListMember and this id. The proof of consent is a file to download from its link.",
        });
    }

    // The names of the profile fields the member has a value for, never the values: a welcome code is a coupon.
    private static string[] ProfileFields(IServiceProvider services, MailingListMember member)
    {
        if (member.Fields is not { Count: > 0 })
        {
            return null;
        }

        var names = services.GetServices<IMailingListProfileFieldProvider>()
            .SelectMany(provider => provider.GetFields())
            .GroupBy(field => field.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().DisplayName.Value, StringComparer.OrdinalIgnoreCase);

        return [.. member.Fields
            .Where(field => !string.IsNullOrWhiteSpace(field.Value))
            .Select(field => names.GetValueOrDefault(field.Key, field.Key))
            .Order(StringComparer.CurrentCultureIgnoreCase)];
    }

    private static async Task<string> UserNameAsync(IServiceProvider services, string userId)
    {
        if (string.IsNullOrEmpty(userId) || services.GetService<UserManager<IUser>>() is not { } users)
        {
            return null;
        }

        return (await users.FindByIdAsync(userId))?.UserName;
    }
}
