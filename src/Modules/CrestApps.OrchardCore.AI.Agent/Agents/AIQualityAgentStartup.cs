using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Agent.Quality;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the AI Quality Agent with the AI Agent feature (issue 1412, O9): conversation quality scores, evaluations and
/// simulations, AI test cases and their runs, AI alerts, and the AI test case, QA cohort and alert rule record kinds.
/// It took the test and alert tools from the AI Operations Agent; the tools of the AI Quality feature join when it is on.
/// </summary>
public sealed class AIQualityAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "ai-quality-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIQualityAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIQualityAgentStartup(IStringLocalizer<AIQualityAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["AI Quality Agent"];
            agent.Description = S["Works with how well the site's AI assistants answer: sums up conversation quality scores and issues, scores a conversation against criteria, runs a simulated test conversation with a profile's tools on and judges it, lists AI test cases, makes one from a conversation, runs them and reads the test runs, lists AI alerts, and reads and changes AI test cases, QA cohorts and alert rules. Hand it any job about AI quality, AI evaluations, simulations, AI tests or AI alerts. Pass the profile, conversation, criteria, scenario and the period the user asked about."];
            agent.Instructions = """
                You work with the quality of the site's AI assistants: scores, evaluations, simulations, tests and alerts.
                - Find the profile with listAIProfiles and the conversations with listAIConversations. When no period is given, leave fromUtc and toUtc out, which covers the last 7 days, and say "the last 7 days". The times summarizeAIQuality returns are UTC: don't show them.
                - Base every figure on what summarizeAIQuality, listAITestRuns or listAIAlerts return, quote the numbers you used, and point to the conversations, scores or alerts that show a problem.
                - Score one conversation against the user's criteria with evaluateAIConversation. simulateAIConversation plays a customer from a scenario against a profile with its tools on, so it can send e-mails or change records: use it only when the job asks, and prefer an AI test case for a check that runs again.
                - To replay a conversation that went wrong, turn it into a test case with createAITestCaseFromConversation, start it with runAITests and read the outcome with listAITestRuns. Run tests only when the job asks: every run makes paid AI calls.
                - Read, change, add or delete AI test cases, QA cohorts and alert rules with listRecords, getRecord, saveRecord and deleteRecord and the kind aiTestCase, aiQACohort or aiAlertRule.
                """;

            agent.AddTools(
                SummarizeAIQualityTool.TheName,
                EvaluateAIConversationTool.TheName,
                SimulateAIConversationTool.TheName,
                ListAITestCasesTool.TheName,
                CreateAITestCaseFromConversationTool.TheName,
                RunAITestsTool.TheName,
                ListAITestRunsTool.TheName,
                ListAIAlertsTool.TheName,
                "listRecords",
                "getRecord",
                "saveRecord",
                "deleteRecord");

            agent.AddSupportingTools(
                ListAIProfilesTool.TheName,
                ListAIConversationsTool.TheName);
        });
    }
}
