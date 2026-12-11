using CrestApps.Core.AI;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Omnichannel.Messaging.AI;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging;

/// <summary>
/// Registers the messaging workspace AI tools whenever the Orchard Core AI Agent feature is on, and the message templates as the
/// <c>messageTemplate</c> record kind of the generic record tools, read and written through the template editor with the
/// permission the Templates page checks. Every tool checks the caller's workspace permission itself, and each
/// conversation tool checks the conversation operation on the conversation, as the workspace does.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
[Feature(MessagingConstants.Feature.Workspace)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMessagingConversationsTool>(ListMessagingConversationsTool.TheName)
            .WithTitle(S["List Messaging Conversations"])
            .WithDescription(S["Lists messaging conversations the caller may see, filtered by scope (mine, unassigned, all), channel, unread, holder, queue, campaign and open, with last message preview and first-response state. The previews are customer messages and are sent to the model provider."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddCoreAITool<GetMessagingConversationTool>(GetMessagingConversationTool.TheName)
            .WithTitle(S["Get Messaging Conversation"])
            .WithDescription(S["Returns one conversation with its recent messages (or those before a given time, to read further back), contact, assignment, status, summary and history of transfers. The messages are the customer's own words and are sent to the model provider."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddCoreAITool<SendMessagingMessageTool>(SendMessagingMessageTool.TheName)
            .WithTitle(S["Send Messaging Message"])
            .WithDescription(S["Sends a message to a customer, either as a reply in an existing conversation or as a new conversation from a chosen address to one recipient, with a subject for e-mail. Refused when the recipient opted out, the address is invalid, or quiet hours apply."])
            .WithCategory(S["Messaging"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<UpdateMessagingConversationTool>(UpdateMessagingConversationTool.TheName)
            .WithTitle(S["Update Messaging Conversation"])
            .WithDescription(S["Changes a conversation's handling state: claim it, set status open/snoozed/closed, mark it read, or set/clear it as a favorite."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddCoreAITool<TransferMessagingConversationTool>(TransferMessagingConversationTool.TheName)
            .WithTitle(S["Transfer Messaging Conversation"])
            .WithDescription(S["Hands a conversation to another agent or to a queue with an optional note. Use the listed transfer targets; an agent who cannot take it is refused."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddCoreAITool<SetMessagingAvailabilityTool>(SetMessagingAvailabilityTool.TheName)
            .WithTitle(S["Set Messaging Availability"])
            .WithDescription(S["Sets whether the calling user is available to be assigned new messaging conversations."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddAIRecordKind<MessageTemplate>("messageTemplate", kind => kind
            .WithTitle(S["Message template"])
            .WithDescription(S["a reusable reply (name and body) an agent drops into a composer, with the kind of work it is for (Scope, empty for the messaging workspace) and whether its Liquid placeholders, such as the contact's name, are filled in (FillsPlaceholders)"])
            .WithPermission(MessagingPermissions.ManageMessaging)
            .UseCatalogManager<IMessageTemplateManager>()
            .WithProjection(template => new
            {
                id = template.ItemId,
                name = template.Name,
                body = template.Body,
                scope = string.IsNullOrEmpty(template.Scope) ? null : template.Scope,
                fillsPlaceholders = template.FillsPlaceholders,
            })
            .UseEditorReplay());

        services.AddCoreAITool<ListMessagingReplyTemplatesTool>(ListMessagingReplyTemplatesTool.TheName)
            .WithTitle(S["List Messaging Reply Templates"])
            .WithDescription(S["Lists the messaging workspace's reply templates with their text, filled in for a conversation's contact when one is named, as the composer offers them. Nothing is sent."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddCoreAITool<ListMessagingBroadcastsTool>(ListMessagingBroadcastsTool.TheName)
            .WithTitle(S["List Messaging Broadcasts"])
            .WithDescription(S["Lists broadcasts with their status, subject, audience and the counts of recipients processed, sent, failed, skipped and still waiting to be sent."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddCoreAITool<SendMessagingBroadcastTool>(SendMessagingBroadcastTool.TheName)
            .WithTitle(S["Send Messaging Broadcast"])
            .WithDescription(S["Queues one message, with a subject for e-mail, to many existing CRM contacts (by contact ID, never typed numbers) or to an audience such as a mailing list, from a chosen address; each recipient gets an individual 1:1 thread at their own address. Opted-out numbers are skipped and text messages wait for quiet hours to end. Costs carrier fees per message."])
            .WithCategory(S["Messaging"])
            .AsExternal()
            .Selectable();
    }
}

/// <summary>
/// Registers the messaging setup AI tools while the Omnichannel Messaging and AI features are on: the agents who text
/// from an address, an entry point's messaging settings, and the routing rules as a record kind of the generic record
/// tools, read and written through their editor with the Routing Rules page's rules. Every tool and kind checks the
/// caller's permission itself.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
[Feature(MessagingConstants.Feature.Workspace)]
public sealed class MessagingSetupAIToolsStartup : StartupBase
{
    /// <summary>
    /// The record kind of a messaging routing rule.
    /// </summary>
    public const string RoutingRuleKind = "messagingRoutingRule";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessagingSetupAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MessagingSetupAIToolsStartup(IStringLocalizer<MessagingSetupAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetTextingAgentsTool>(SetTextingAgentsTool.TheName)
            .WithTitle(S["Set Texting Agents"])
            .WithDescription(S["Sets which agents text from one of the business's addresses, on every messaging channel it has. The list replaces the current one; an agent can text from one address per channel."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddCoreAITool<SaveMessagingEntryPointSettingsTool>(SaveMessagingEntryPointSettingsTool.TheName)
            .WithTitle(S["Save Messaging Entry Point Settings"])
            .WithDescription(S["Sets how a texting or e-mail entry point hands out its conversations (a shared pool, or routed by the routing rules), its auto-reply and its auto-reply while closed."])
            .WithCategory(S["Messaging"])
            .Selectable();

        services.AddAIRecordKind<MessagingRoutingRule>(RoutingRuleKind, kind => kind
            .WithTitle(S["Messaging routing rule"])
            .WithDescription(S["a rule that hands out messaging conversations: when it runs (new conversation, contact replied, waiting so many minutes), which channels, addresses, queues and campaigns it covers, where its agents come from (a queue's signed-in agents, teams, roles or users), the strategy, its order and whether it is on"])
            .WithPermission(MessagingPermissions.ManageRoutingRules)
            .UseCatalogManager<ICatalogManager<MessagingRoutingRule>>()
            .WithProjection(rule => new
            {
                id = rule.ItemId,
                displayText = rule.DisplayText,
                description = rule.Description,
                enabled = rule.Enabled,
                order = rule.Order,
                triggers = rule.Triggers.ToString(),
                waitingMinutes = rule.WaitingMinutes,
                channels = rule.Channels,
                serviceAddresses = rule.ServiceAddresses,
                queueIds = rule.QueueIds,
                campaignIds = rule.CampaignIds,
                candidateSource = rule.CandidateSource,
                candidateQueueId = rule.CandidateQueueId,
                teamIds = rule.TeamIds,
                roleNames = rule.RoleNames,
                userIds = rule.UserIds,
                strategy = rule.Strategy,
                onlyAvailableAgents = rule.OnlyAvailableAgents,
                respectMaxConcurrent = rule.RespectMaxConcurrent,
            })
            .UseEditorReplay());
    }
}
