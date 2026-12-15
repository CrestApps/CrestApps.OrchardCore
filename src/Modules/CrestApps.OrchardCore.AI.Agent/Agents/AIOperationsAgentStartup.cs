using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.Analytics;
using CrestApps.OrchardCore.AI.Agent.ChatSessions;
using CrestApps.OrchardCore.AI.Agent.Memory;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.Quality;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the AI Operations Agent with the AI Agent feature. It carries the tools that read AI profiles and AI
/// conversations and read or change what the AI remembers about a contact; the tools for deleting conversations,
/// clearing a user's memory, chat interactions and chat analytics join when their features are on. The AI test, alert,
/// evaluation and simulation tools moved to the AI Quality Agent (issue 1412, O9).
/// </summary>
public sealed class AIOperationsAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "ai-operations-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIOperationsAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIOperationsAgentStartup(IStringLocalizer<AIOperationsAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["AI Operations Agent"];
            agent.Description = S["Works with the site's AI conversations and what the AI remembers: lists and reads AI conversations and their transcripts, deletes the user's own conversations (and, for people allowed to delete all chat sessions, anyone's or all of a profile's, for example on a request to be forgotten), runs a conversation's post-session analysis again, reads, replaces or clears what the AI remembers about a contact and rebuilds it from past conversations, clears what it remembers about a user, lists and deletes the user's own chat interactions, queries chat usage figures, and reads how an AI profile is set up. It does not run AI tests, evaluations, simulations or alerts (the AI Quality Agent does). Hand it any job about AI conversations, AI memory, chat interactions or chat analytics. Pass the profile, conversation, contact or user and the period the user asked about."];
            agent.Instructions = """
                You work with the site's AI conversations, AI memory, chat interactions and chat analytics.
                - Work out which profile, conversation, contact and period the job is about: find the profile with listAIProfiles and the conversations with listAIConversations. When no period is given, use the last 7 days and say so.
                - Base every figure on what queryChatSessionMetrics returns and quote the numbers you used.
                - Read a contact's memory with getAIContactMemory before you replace or clear it with setAIContactMemory; rebuildContactAIMemory rewrites it from the contact's past conversations in the background.
                - reanalyzeAIConversation runs the profile's post-session tasks on a conversation again; it makes paid model calls, so run it only when the job asks.
                - deleteAIConversation, setAIContactMemory with an empty text, clearAIUserMemory and deleteChatInteraction cannot be undone. Use them only when the job asks, and delete another person's conversations or all of a profile's only when the job says so.
                - You can read a profile with viewAIProfile but not change it, so describe a fix you suggest instead of saying it was applied.
                """;

            agent.AddTools(
                ListAIConversationsTool.TheName,
                ViewAIConversationTool.TheName,
                DeleteAIConversationTool.TheName,
                ReanalyzeAIConversationTool.TheName,
                GetAIContactMemoryTool.TheName,
                SetAIContactMemoryTool.TheName,
                "rebuildContactAIMemory",
                ClearAIUserMemoryTool.TheName,
                "listChatInteractions",
                "deleteChatInteraction",
                QueryChatSessionMetricsTool.TheName,
                ListAIProfilesTool.TheName,
                ViewAIProfileTool.TheName);

            agent.AddSupportingTools("findParty");
        });
    }
}
