using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Workflows;
using CrestApps.OrchardCore.AI.Agent.Workflows.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Workflows;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the tools that design, run and manage workflows and their instances, when the Workflows feature is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowsToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WorkflowsToolsStartup(IStringLocalizer<WorkflowsToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetWorkflowActivityTool>(GetWorkflowActivityTool.TheName)
            .WithTitle(S["Get workflow activity"])
            .WithDescription(S["Returns, for up to 10 activity names, the JSON schema of the activity's properties, its outcomes (and whether they depend on its settings), its outputs and the values it provides to later activities. Call it for every activity type before adding or editing one."])
            .WithCategory(S["Workflow management"])
            .AsRead()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();

        // A new workflow is saved disabled and changes nothing outside the site, so it does not ask; going live is the one
        // step that asks, in setWorkflowTypeEnabled.
        services.AddCoreAITool<EditWorkflowDraftTool>(EditWorkflowDraftTool.TheName)
            .WithTitle(S["Edit workflow draft"])
            .WithDescription(S["Builds a new workflow from a list of operations (add activities, connect their outcomes, declare variables, set the execution settings) and saves it disabled, so nothing runs until setWorkflowTypeEnabled turns it on. It generates the activity IDs, refuses unknown activities, settings and outcomes with the closest valid names, and says which checks it could not run; validateOnly checks without saving. Changing an existing workflow is not possible yet: it returns the designer link."])
            .WithCategory(S["Workflow management"])
            .AsWrite()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();

        services.AddCoreAITool<ListWorkflowTypeVersionsTool>(ListWorkflowTypeVersionsTool.TheName)
            .WithTitle(S["List workflow type versions"])
            .WithDescription(S["Lists a workflow's versions (number, who published it, when)."])
            .WithCategory(S["Workflow management"])
            .AsRead()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();

        services.AddCoreAITool<CloneWorkflowTypeTool>(CloneWorkflowTypeTool.TheName)
            .WithTitle(S["Clone workflow type"])
            .WithDescription(S["Creates a copy of a workflow under a new name, with its activities, transitions, variables and settings. The copy is created disabled so it does not react to the same events as the original."])
            .WithCategory(S["Workflow management"])
            .AsWrite()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();

        // Enabling makes a workflow react to events, which can send emails and call other sites: going live asks once.
        services.AddCoreAITool<SetWorkflowTypeEnabledTool>(SetWorkflowTypeEnabledTool.TheName)
            .WithTitle(S["Enable or disable workflow type"])
            .WithDescription(S["Enables or disables a workflow. Enabled, its start events start instances again; disabled, its events no longer start instances and its HTTP URL answers not found, while waiting instances are kept. Takes effect at once, without publishing."])
            .WithCategory(S["Workflow management"])
            .AsSecurity()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();

        services.AddCoreAITool<DeleteWorkflowTypeTool>(DeleteWorkflowTypeTool.TheName)
            .WithTitle(S["Delete workflow type"])
            .WithDescription(S["Permanently deletes one or more workflows with their versions, draft, instances and journals. Prefer setWorkflowTypeEnabled with enabled false when the user only wants a workflow to stop."])
            .WithCategory(S["Workflow management"])
            .AsDestructive()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();

        services.AddCoreAITool<ListWorkflowInstancesTool>(ListWorkflowInstancesTool.TheName)
            .WithTitle(S["List workflow instances"])
            .WithDescription(S["Lists the instances of one workflow or of all workflows, with paging. Each row has the instance ID, workflow, version, status, creation date, fault message, what it waits on and when a retry is due."])
            .WithCategory(S["Workflow management"])
            .AsRead()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();

        services.AddCoreAITool<GetWorkflowInstanceTool>(GetWorkflowInstanceTool.TheName)
            .WithTitle(S["Get workflow instance"])
            .WithDescription(S["Returns one instance: status, the version it runs on, the activities it waits on, its variable values, its fault and faulted activity, pending retry, parent and child instances, and its journal (activities run, outcomes, durations, errors). Use it to explain what a run did or why it failed; pass sequence to get the recorded data of one activity run."])
            .WithCategory(S["Workflow management"])
            .AsRead()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();

        services.AddCoreAITool<RunWorkflowTypeTool>(RunWorkflowTypeTool.TheName)
            .WithTitle(S["Run workflow type"])
            .WithDescription(S["Starts a new instance of an enabled workflow's published version that starts with \"Started by Workflow\", with values for its input variables, and returns the instance ID, status, fault and output variables. Workflows that start with another event cannot be started this way; for an HTTP Request start it returns the URL and method instead."])
            .WithCategory(S["Workflow management"])
            .AsDestructive()
            .RequirePermission(WorkflowsPermissions.ExecuteWorkflows)
            .Selectable();

        services.AddCoreAITool<RerunWorkflowInstancesTool>(RerunWorkflowInstancesTool.TheName)
            .WithTitle(S["Rerun workflow instances"])
            .WithDescription(S["Runs instances again: retry continues faulted instances from the activity that faulted (or a given activity) with their state; restart starts a new instance on the published version with the original input. Activities run again, so emails, HTTP calls and content changes can repeat."])
            .WithCategory(S["Workflow management"])
            .AsDestructive()
            .RequirePolicy<RerunWorkflowInstancesPolicy>()
            .Selectable();

        services.AddCoreAITool<CancelWorkflowInstancesTool>(CancelWorkflowInstancesTool.TheName)
            .WithTitle(S["Cancel workflow instances"])
            .WithDescription(S["Cancels instances that have not ended: they become 'Aborted', stop waiting for their events and drop a pending retry. A cancelled instance cannot be resumed."])
            .WithCategory(S["Workflow management"])
            .AsDestructive()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();

        services.AddCoreAITool<DeleteWorkflowInstancesTool>(DeleteWorkflowInstancesTool.TheName)
            .WithTitle(S["Delete workflow instances"])
            .WithDescription(S["Permanently deletes instances and their journals. Use cancelWorkflowInstances when the history should be kept."])
            .WithCategory(S["Workflow management"])
            .AsDestructive()
            .RequirePermission(WorkflowsPermissions.ManageWorkflows)
            .Selectable();
    }
}
