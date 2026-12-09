using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.MailingLists.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.MailingLists;

/// <summary>
/// Adds the Mailing Lists Agent while the Mailing Lists and AI Agent features are on. It carries the mailing list tools;
/// the Mailchimp, timeline and coupon tools join when their features are on. It has no send tool: newsletters go out as
/// campaigns or broadcasts through the e-mail channel, which the marketing and customer service agents send.
/// </summary>
[Feature(MailingListsConstants.Features.MailingLists)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MailingListsAIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "mailing-lists-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListsAIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MailingListsAIAgentStartup(IStringLocalizer<MailingListsAIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Mailing Lists Agent"];
            agent.Description = S["Works with the site's mailing lists (newsletters people sign up to) and their members: lists, creates, changes and deletes lists and their settings (confirmation, consent text, provider, Mailchimp audience, welcome coupon), finds members and reads the evidence of their consent, adds a person the user holds consent for, unsubscribes or erases addresses, sends new confirmation links, checks and retries the sync with Mailchimp, and changes the Mailing Lists settings (e-mail templates, proof of consent, Mailchimp connection). It does not send newsletters. Hand it any job about mailing lists, newsletter sign-ups, subscribers, unsubscribes, privacy erasures of an address, proof of consent or Mailchimp. Pass the list's name or id, the e-mail addresses, where a person agreed, and the reason the user gave."];
            agent.Instructions = """
                You work with the site's mailing lists and their members. You never send a newsletter: a newsletter to a list is a campaign the marketing agent sends with sendMarketingCampaign, or a broadcast the customer service agent sends with sendMessagingBroadcast. Say so when asked to send one.
                - Find lists and their ids with listMailingLists, and members with listMailingListMembers (by list with filters, or every list of one e-mail address). Read one member with getMailingListMember, and its history with getTimeline, recordKind MailingListMember and the member's id. Give the proof-of-consent link; never guess where or how a person agreed.
                - Create, change or delete a list with saveRecord or deleteRecord and the kind mailingList. Call saveRecord with empty values to get the editor's fields, and send only the fields to change. A list switched to Mailchimp shows its Mailchimp card (audience, tags, merge fields) only after that save, so set those in a second save; listMailchimpAudiences gives the audience ids. A welcome coupon takes a coupon id from listCoupons. Deleting a list keeps its members.
                - Add a person with addMailingListMember only when the user says they hold the person's consent to receive that list and says where the person agreed; never assume it. An address that left a list can only come back by its own new sign-up.
                - unsubscribeMailingListMembers and eraseMailingListAddress cannot be undone. Erase only for a privacy request: it deletes the address on every list and Mailchimp deletes it for good. To stop e-mails, unsubscribe.
                - resendMailingListConfirmation e-mails a new link only to members who wait for one; report the ones skipped or held back.
                - For sync problems, read getMailingListSyncStatus, check the connection with testMailchimpConnection, then retryMailingListSync. registerMailchimpWebhook and createMailchimpMergeField change the Mailchimp audience: run them only when the user asks.
                - The Mailing Lists settings (e-mail templates, how sign-up addresses are kept as proof of consent, the Mailchimp secret name and server prefix) are the settings group mailing-lists: read it with getSiteSettings and send only the fields to change to updateSiteSettings. The Mailchimp API key itself stays in Secrets; never ask for it.
                """;

            agent.AddTools(
                ListMailingListsTool.TheName,
                ListMailingListMembersTool.TheName,
                GetMailingListMemberTool.TheName,
                AddMailingListMemberTool.TheName,
                UnsubscribeMailingListMembersTool.TheName,
                ResendMailingListConfirmationTool.TheName,
                RetryMailingListSyncTool.TheName,
                EraseMailingListAddressTool.TheName,
                GetMailingListSyncStatusTool.TheName,
                "testMailchimpConnection",
                "listMailchimpAudiences",
                "registerMailchimpWebhook",
                "createMailchimpMergeField",
                "saveRecord",
                "deleteRecord",
                "getSiteSettings",
                "updateSiteSettings",
                "getTimeline",
                "listCoupons");
        });
    }
}
