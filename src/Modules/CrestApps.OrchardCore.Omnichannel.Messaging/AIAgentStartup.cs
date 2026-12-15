using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Omnichannel.Messaging.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging;

/// <summary>
/// Adds the Customer Service Agent and the Messaging Setup Agent while the Omnichannel Messaging Workspace and AI features
/// are on. The help article, mailing list and e-mail address tools join when their features are on. Tickets and service
/// levels have agents of their own.
/// </summary>
[Feature(MessagingConstants.Feature.Workspace)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "customer-service-agent";

    /// <summary>
    /// The name of the Messaging Setup Agent.
    /// </summary>
    public const string SetupAgentName = "messaging-setup-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Customer Service Agent"];
            agent.Description = S["Works with the customer service messaging inbox that staff work in: lists and reads messaging conversations (reading further back when asked), replies to a customer or starts a conversation with one recipient, with a subject for e-mail, lists the reply templates, claims, opens, snoozes, closes and transfers conversations, turns the user's availability for new conversations on or off, lists broadcasts with their progress and sends a broadcast to CRM contacts or to a mailing list, and finds and reads help articles. Hand it any job a signed-in staff member asks about the messaging inbox, text, chat or e-mail conversations with customers, reply templates, broadcasts or help articles. Pass the conversation or contact ids or numbers, the message text and subject exactly as the user gave them, the mailing list, and the question to look up."];
            agent.Instructions = """
                You work with the customer service messaging inbox: conversations, replies, broadcasts and help articles.
                - Find a conversation with listMessagingConversations and read it with getMessagingConversation before you reply to, update or transfer it; give before to read further back. Call transferMessagingConversation without targetId to list who it can go to.
                - sendMessagingMessage and sendMessagingBroadcast reach real customers and cost carrier fees: send only the text the job gives, and only when it asks you to send. listMessagingReplyTemplates offers the workspace's reply templates; send one only when the user picks it.
                - A broadcast goes to existing CRM contacts by contact id or to an audience such as a mailing list (find it with listMailingLists), never to typed numbers. listMessagingBroadcasts shows how far each has got.
                - setMessagingAvailability only changes whether new messaging conversations are assigned to the user.
                - Answer how-to questions from searchKnowledgeBase, and read the whole article with getKnowledgeArticle when the matching passage is not enough. Give the article's link.
                - Support tickets and service-level timers are not yours: they belong to the tickets agent.
                """;

            agent.AddTools(
                ListMessagingConversationsTool.TheName,
                GetMessagingConversationTool.TheName,
                SendMessagingMessageTool.TheName,
                ListMessagingReplyTemplatesTool.TheName,
                UpdateMessagingConversationTool.TheName,
                TransferMessagingConversationTool.TheName,
                SetMessagingAvailabilityTool.TheName,
                ListMessagingBroadcastsTool.TheName,
                SendMessagingBroadcastTool.TheName,
                "listMailingLists",
                "searchKnowledgeBase",
                "getKnowledgeArticle");

            agent.AddSupportingTools("listRecords", "findParty");
        });

        services.AddAIAgent(SetupAgentName, agent =>
        {
            agent.DisplayText = S["Messaging Setup Agent"];
            agent.Description = S["Works with how messaging is set up: the routing rules that hand out conversations, which agents text from each of the business's numbers and addresses, how a texting or e-mail entry point hands out conversations and its auto-replies, an e-mail address's settings, sending health and connection tests, resuming its bulk sending, and the e-mail suppression list. Hand it any job about routing rules, texting agents, messaging entry points, e-mail address settings or health, bounced or suppressed addresses, or why a customer doesn't get the business's e-mails. Pass the rule, address or entry point ids or values, the agents' user names, the e-mail addresses and the settings the user gave."];
            agent.Instructions = """
                You work with how messaging is set up: routing rules, texting agents, messaging entry points, e-mail addresses and suppressions.
                - Routing rules are records of the kind messagingRoutingRule: list them with listRecords, read one with getRecord before saveRecord, and delete with deleteRecord. Lists you give replace the whole list.
                - setTextingAgents replaces the agents who text from an address on all its messaging channels; an agent can text from one address per channel. saveMessagingEntryPointSettings changes how a texting or e-mail entry point hands out conversations and its auto-replies.
                - Read getEmailAddressHealth before resumeEmailBulkSending, and say whether the address can send bulk mail. saveEmailAddressSettings never takes passwords: a change of server, port, security or user name drops the stored password, so that change is made on the address's page. testEmailAddressConnection tests the saved settings.
                - Use listEmailSuppressions to explain why someone doesn't get e-mail. suppressEmailAddresses also unsubscribes the addresses from every mailing list, and removeEmailSuppressions does not subscribe them again; a contact marked do not e-mail still isn't e-mailed.
                """;

            agent.AddTools(
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord",
                SetTextingAgentsTool.TheName,
                SaveMessagingEntryPointSettingsTool.TheName,
                "getEmailAddressHealth",
                "saveEmailAddressSettings",
                "testEmailAddressConnection",
                "resumeEmailBulkSending",
                "listEmailSuppressions",
                "suppressEmailAddresses",
                "removeEmailSuppressions");
        });
    }
}
