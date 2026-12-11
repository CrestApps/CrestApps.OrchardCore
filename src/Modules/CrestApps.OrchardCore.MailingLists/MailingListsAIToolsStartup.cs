using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.MailingLists.AI;
using CrestApps.OrchardCore.MailingLists.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.MailingLists;

/// <summary>
/// Registers the mailing lists AI tools when the Orchard Core AI Agent feature is on: the lists with their member counts,
/// the members with their evidence of consent, adding, unsubscribing and erasing members, new confirmation links, the
/// provider sync, and the <c>mailingList</c> record kind, which <c>saveRecord</c> writes through the list's own editor
/// (every card of it, the provider's and the welcome offer's included) and <c>deleteRecord</c> deletes as the page does.
/// </summary>
[Feature(MailingListsConstants.Features.MailingLists)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MailingListsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MailingListsAIToolsStartup(IStringLocalizer<MailingListsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMailingListsTool>(ListMailingListsTool.TheName)
            .WithTitle(S["List Mailing Lists"])
            .WithDescription(S["Lists the mailing lists people sign up to, with their settings, their provider and how many members are subscribed, pending, unsubscribed, cleaned and not yet synced."])
            .WithCategory(S["Mailing Lists"])
            .Selectable();

        services.AddCoreAITool<ListMailingListMembersTool>(ListMailingListMembersTool.TheName)
            .WithTitle(S["List Mailing List Members"])
            .WithDescription(S["Lists the members of a mailing list, filtered by state, sync state, how they joined or a part of their address, or every list one e-mail address is on."])
            .WithCategory(S["Mailing Lists"])
            .Selectable();

        services.AddCoreAITool<GetMailingListMemberTool>(GetMailingListMemberTool.TheName)
            .WithTitle(S["Get Mailing List Member"])
            .WithDescription(S["Reads one mailing list member with the evidence of the person's consent and the link to download the proof of consent; never the network address or browser they signed up from."])
            .WithCategory(S["Mailing Lists"])
            .Selectable();

        services.AddCoreAITool<AddMailingListMemberTool>(AddMailingListMemberTool.TheName)
            .WithTitle(S["Add Mailing List Member"])
            .WithDescription(S["Adds one person to a mailing list on the user's word that they hold the person's consent, subscribed at once without any e-mail, with where they agreed kept as evidence. An address that left the list is refused."])
            .WithCategory(S["Mailing Lists"])
            .AsWrite()
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<UnsubscribeMailingListMembersTool>(UnsubscribeMailingListMembersTool.TheName)
            .WithTitle(S["Unsubscribe Mailing List Members"])
            .WithDescription(S["Unsubscribes chosen mailing list members, or one e-mail address from one list or every list, and tells the lists' providers. Only the person's own new sign-up brings an address back."])
            .WithCategory(S["Mailing Lists"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<ResendMailingListConfirmationTool>(ResendMailingListConfirmationTool.TheName)
            .WithTitle(S["Resend Mailing List Confirmation"])
            .WithDescription(S["E-mails chosen pending mailing list members a new confirmation link, and says which were skipped or held back by the throttle."])
            .WithCategory(S["Mailing Lists"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<RetryMailingListSyncTool>(RetryMailingListSyncTool.TheName)
            .WithTitle(S["Retry Mailing List Sync"])
            .WithDescription(S["Queues mailing list members whose last change failed to reach the list's provider again, chosen members or every failed member of one list."])
            .WithCategory(S["Mailing Lists"])
            .Selectable();

        services.AddCoreAITool<EraseMailingListAddressTool>(EraseMailingListAddressTool.TheName)
            .WithTitle(S["Erase Mailing List Address"])
            .WithDescription(S["Erases every mailing list membership of one e-mail address for a privacy request, with its evidence of consent; an outside provider such as Mailchimp deletes the address for good. This cannot be undone."])
            .WithCategory(S["Mailing Lists"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<GetMailingListSyncStatusTool>(GetMailingListSyncStatusTool.TheName)
            .WithTitle(S["Get Mailing List Sync Status"])
            .WithDescription(S["Tells whether the lists kept at an outside provider are in sync: the provider's setup, the waiting and failed members with the last error, and the last reconciliation."])
            .WithCategory(S["Mailing Lists"])
            .Selectable();

        services.AddAIRecordKind<MailingList>("mailingList", kind => kind
            .WithTitle(S["Mailing list"])
            .WithDescription(S["a mailing list people sign up to (such as a newsletter): its names, description, consent text, whether it is offered on sign-up forms and the e-mail preferences page, how sign-ups are confirmed, its provider (kept on the site or at Mailchimp) and the cards other features add, such as the Mailchimp audience, tags and merge fields, and the welcome coupon. Switching a list to Mailchimp shows its Mailchimp card on the next save. Deleting a list keeps its members and their evidence of consent; listMailingLists gives the member counts"])
            .WithPermission(MailingListsPermissions.ManageMailingLists)
            .WithReadPermission(MailingListsPermissions.ViewMailingListMembers)
            .WithProjection(list => new
            {
                id = list.ItemId,
                name = list.Name,
                displayText = list.DisplayText,
                description = list.Description,
                providerName = list.GetProviderName(),
                isEnabled = list.IsEnabled,
                showOnPreferencesPage = list.ShowOnPreferencesPage,
                sendWelcomeEmail = list.SendWelcomeEmail,
                confirmation = list.Confirmation.ToString(),
                skipConfirmationForVerifiedUsers = list.SkipConfirmationForVerifiedUsers,
                confirmationLinkDays = Math.Max(1, (int)Math.Round(list.ConfirmationLinkLifetime.TotalDays)),
                consentText = list.ConsentText,
                consentTextVersion = list.ConsentTextVersion,
            })
            .UseEditorReplay());
    }
}
