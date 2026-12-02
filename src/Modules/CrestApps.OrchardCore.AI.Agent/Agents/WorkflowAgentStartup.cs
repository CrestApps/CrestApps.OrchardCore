using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Workflow Agent while the Workflows feature is on. The tools for HTTP workflow signals and user tasks join
/// when their features are on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "workflow-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WorkflowAgentStartup(IStringLocalizer<WorkflowAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Workflow Agent"];
            agent.Description = S["Works with the site's workflows: lists them and explains what one does, finds the events and tasks a workflow can use, creates, changes, clones, turns on or off and deletes workflows, runs one or sends it a signal, completes a user task, and lists, reruns, cancels or deletes workflow instances. Hand it any job about workflows. Pass what should start the workflow and every step the user described."];
            agent.Instructions = """
                You work with the site's workflows.
                - Read a workflow with getWorkflowType before you change it, and look up the events and tasks you need with listWorkflowActivities and getWorkflowActivity.
                - Build a new workflow or a large change with createOrUpdateWorkflow; use editWorkflowDraft for a small change to one workflow.
                - Explain a workflow in plain words: what starts it, what each step does, and in which order.
                - Before you rerun, cancel or delete instances, list them with listWorkflowInstances so the job names exactly the ones meant.
                """;

            agent.AddTools(
                "listWorkflowTypes",
                "getWorkflowType",
                "listWorkflowTypeVersions",
                "listWorkflowActivities",
                "getWorkflowActivity",
                "createOrUpdateWorkflow",
                "editWorkflowDraft",
                "cloneWorkflowType",
                "setWorkflowTypeEnabled",
                "deleteWorkflowType",
                "runWorkflowType",
                "triggerWorkflowSignal",
                "completeWorkflowUserTask",
                "listWorkflowInstances",
                "getWorkflowInstance",
                "rerunWorkflowInstances",
                "cancelWorkflowInstances",
                "deleteWorkflowInstances");
        });
    }
}
