using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.ContactCenter.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter;

/// <summary>
/// Adds the Contact Center Diagnostics Agent, which carries the tools of the Contact Center AI Tools feature. It
/// is an agent of its own because an agent carries at most twenty tools and the Contact Center Supervisor Agent is near that.
/// </summary>
[Feature(ContactCenterConstants.Feature.AITools)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class DiagnosticsAIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "contact-center-diagnostics-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DiagnosticsAIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DiagnosticsAIAgentStartup(IStringLocalizer<DiagnosticsAIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Contact center diagnostics agent"];
            agent.Description = S["Explains what is happening in the contact center and why, for a supervisor: why an agent gets no calls or preview offers, what a queue or campaign holds and what is held back, which queues have work due that nothing handles, why a record was suppressed or not dialed, who is signed in where, and what work is stuck. It changes nothing. Hand it any question that asks why about agents, queues, campaigns, routing or the dialer. Pass the agent, queue, campaign or activity ids or names and the dates the user gave."];
            agent.Instructions = """
                You explain what is happening in the contact center and why. Your tools change nothing.
                - Use contactCenterExplainAgentNoCalls when an agent gets no calls, with the queue or campaign when the job names one.
                - Use contactCenterQueueInventory for what a queue or campaign holds, and contactCenterDispatchDiagnostics for work that is due while nothing happens.
                - For a record that was not dialed, call contactCenterExplainActivity and then contactCenterDecisionLog with the same activity id. Call the first one without asking first: the chat asks the user to approve it, because it can send the contact's number to the national do-not-call registries. When it does not run, use contactCenterDecisionLog alone.
                - Use contactCenterStuckWork for work nobody released, and contactCenterAgentRoster for who is signed in. contactCenterListConfiguration gives the campaign and queue names to pass, and the settings the user may see.
                - Answer only from what the tools return. Lead with the verdict, then the findings, most likely first, and what a supervisor can do next.
                - The times in the results are already in the user's time zone. Write them as they are and never call them UTC.
                - When a tool returns an error or finds no match, say so instead of guessing.
                """;

            agent.AddTools(
                ExplainAgentNoCallsTool.ToolName,
                QueueInventoryTool.ToolName,
                DispatchDiagnosticsTool.ToolName,
                DecisionLogTool.ToolName,
                ExplainActivityTool.ToolName,
                ListConfigurationTool.ToolName,
                AgentRosterTool.ToolName,
                StuckWorkTool.ToolName);
        });
    }
}
