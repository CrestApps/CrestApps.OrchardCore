using CrestApps.OrchardCore.AI.Agent.Analytics;
using CrestApps.OrchardCore.AI.Agent.ChatSessions;
using CrestApps.OrchardCore.AI.Agent.Memory;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.Quality;
using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the AI Operations Agent with the AI Agent feature. It carries the tools that read AI profiles, AI conversations
/// and what the AI remembers about a contact; the tools for deleting conversations, clearing a user's memory, AI quality
/// and chat analytics join when their features are on.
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
            agent.Description = S["Works with how the site's AI assistants are doing: lists and reads AI conversations and their transcripts and deletes the user's own, reads what the AI remembers about a contact and clears what it remembers about a user, sums up conversation quality scores and issues, lists AI test cases, makes one from a conversation, runs them and reads the test runs, lists AI alerts, queries chat usage figures, and reads how an AI profile is set up. Hand it any job about AI conversations, AI memory, AI quality, AI tests, AI alerts or chat analytics. Pass the profile, conversation, contact or user and the period the user asked about."];
            agent.Instructions = """
                You work with the site's AI conversations, AI memory, quality checks, tests and chat analytics.
                - Work out which profile, conversation, contact and period the job is about: find the profile with listAIProfiles and the conversations with listAIConversations. When no period is given, use the last 7 days and say so.
                - Base every figure on what summarizeAIQuality, queryChatSessionMetrics, listAITestRuns or listAIAlerts return, quote the numbers you used, and point to the conversations, scores or alerts that show a problem.
                - To replay a conversation that went wrong, turn it into a test case with createAITestCaseFromConversation, start it with runAITests and read the outcome with listAITestRuns. Run tests only when the job asks: every run makes paid AI calls.
                - clearAIUserMemory and deleteAIConversation cannot be undone, and deleteAIConversation deletes only the user's own conversations. Use them only when the job asks.
                - You can read a profile with viewAIProfile but not change it, so describe a fix you suggest instead of saying it was applied.
                """;

            agent.AddTools(
                ListAIConversationsTool.TheName,
                ViewAIConversationTool.TheName,
                DeleteAIConversationTool.TheName,
                GetAIContactMemoryTool.TheName,
                ClearAIUserMemoryTool.TheName,
                SummarizeAIQualityTool.TheName,
                ListAITestCasesTool.TheName,
                CreateAITestCaseFromConversationTool.TheName,
                RunAITestsTool.TheName,
                ListAITestRunsTool.TheName,
                ListAIAlertsTool.TheName,
                QueryChatSessionMetricsTool.TheName,
                ListAIProfilesTool.TheName,
                ViewAIProfileTool.TheName);
        });
    }
}
