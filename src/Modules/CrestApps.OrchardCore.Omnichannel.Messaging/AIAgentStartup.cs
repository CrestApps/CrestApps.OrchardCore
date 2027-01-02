using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Omnichannel.Messaging.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging;

/// <summary>
/// Adds the Customer Service Agent while the Omnichannel Messaging Workspace and AI features are on. The ticket, help
/// article and service level tools join when their features are on.
/// </summary>
[Feature(MessagingConstants.Feature.Workspace)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "customer-service-agent";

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
            agent.DisplayText = S["Customer service agent"];
            agent.Description = S["Works with support tickets and the customer service inbox that staff work in: finds the tickets of a customer or about a subject, reads, opens, answers, updates, closes, merges and links tickets and logs the user's time on them, finds the tickets that miss their target before a time, finds and reads help articles, lists and reads messaging conversations, replies to a customer or starts a conversation with one recipient, claims, opens, snoozes, closes and transfers conversations, lists and sends broadcasts to CRM contacts, and checks service-level timers and the work at risk of missing them. Hand it any job a signed-in staff member asks about what a customer wrote or asked for, support tickets, help articles, text or chat conversations with customers, broadcasts or SLA deadlines. Pass the customer's name and what it is about, the conversation, ticket or contact ids or numbers, the message text exactly as the user gave it, the desk, team, status, priority or assignee, the time, and the question to look up."];
            agent.Instructions = """
                You work with the customer service inbox: messaging conversations and broadcasts, support tickets, help articles and service levels.
                - Find a conversation with listMessagingConversations and read it with getMessagingConversation before you reply to, update or transfer it. Call transferMessagingConversation without targetId to list who it can go to.
                - sendMessagingMessage and sendMessagingBroadcast reach real customers and cost carrier fees: send only the text the job gives, and only when it asks you to send. A broadcast goes to existing CRM contacts by contact id, never to typed numbers.
                - Look up desk, status, priority and category ids with listTicketOptions before createTicket or updateTicket, and find a ticket with searchTickets or getTicket before you reply. addTicketReply e-mails a public reply to the requester; set internal to true for a note only staff see.
                - Find a customer's ticket with searchTickets: give the person's or the business's name as requester, or words of the subject as query. Don't look the customer up first.
                - searchTickets with dueBefore lists the tickets that miss a service-level target before a time, soonest first, and with overdue those already past one. Its times are in the user's time zone.
                - mergeTickets closes a ticket for good: read both first, and use linkTicket when they are only related.
                - Answer how-to questions from searchKnowledgeBase, and read the whole article with getKnowledgeArticle when the matching passage is not enough. Give the article's link.
                - getServiceLevelTimers takes the record's id from its own tools (for a ticket, the id from searchTickets, not its number). listServiceLevelRisks lists the work that is past due or at risk.
                """;

            agent.AddTools(
                ListMessagingConversationsTool.TheName,
                GetMessagingConversationTool.TheName,
                SendMessagingMessageTool.TheName,
                UpdateMessagingConversationTool.TheName,
                TransferMessagingConversationTool.TheName,
                ListMessagingBroadcastsTool.TheName,
                SendMessagingBroadcastTool.TheName,
                "listTicketOptions",
                "searchTickets",
                "getTicket",
                "createTicket",
                "addTicketReply",
                "updateTicket",
                "mergeTickets",
                "linkTicket",
                "logTicketTime",
                "searchKnowledgeBase",
                "getKnowledgeArticle",
                "getServiceLevelTimers",
                "listServiceLevelRisks");
        });
    }
}
